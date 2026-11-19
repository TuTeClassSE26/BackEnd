using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Curriculum;
using TuteClass.Domain.Entities.Curriculum;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence.Seeders;

public sealed class CurriculumSeederTests
{
    [Fact]
    public async Task SeedAsync_IsIdempotent_AndUpdatesNameWithoutDuplicatingCode()
    {
        var directory = Path.Combine(Path.GetTempPath(), "tuteclass-curriculum-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "kntt", "toan"));
        var file = Path.Combine(directory, "kntt", "toan", "12.json");
        await File.WriteAllTextAsync(file, Slice("Đạo hàm"));

        await using var db = CreateDb();
        var seeder = new CurriculumSeeder(NullLogger<CurriculumSeeder>.Instance)
        {
            DataDirectoryOverride = directory
        };

        await seeder.SeedAsync(db, CancellationToken.None);
        await seeder.SeedAsync(db, CancellationToken.None);

        var codes = await db.CurriculumNodes.IgnoreQueryFilters().Select(node => node.Code).ToListAsync();
        codes.Should().OnlyHaveUniqueItems();
        codes.Should().BeEquivalentTo(
            "kntt.toan.12.ch01",
            "kntt.toan.12.ch01.b01",
            "kntt.toan.12.ch01.b01.k01");

        await File.WriteAllTextAsync(file, Slice("Đạo hàm cập nhật"));
        await seeder.SeedAsync(db, CancellationToken.None);

        var chapter = await db.CurriculumNodes.SingleAsync(node => node.Code == "kntt.toan.12.ch01");
        chapter.Name.Should().Be("Đạo hàm cập nhật");
        (await db.CurriculumNodes.CountAsync()).Should().Be(3);
    }

    [Fact]
    public async Task SeedAsync_KeepsKnowledgeCode_WhenEarlierJunkRowIsRemoved()
    {
        var directory = Path.Combine(Path.GetTempPath(), "tuteclass-curriculum-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "kntt", "toan"));
        var file = Path.Combine(directory, "kntt", "toan", "12.json");
        await File.WriteAllTextAsync(file, KnowledgeSlice(
            """{ "name": "Năng lực tự chủ và tự học:" }, { "name": "Giải phương trình.", "cognitiveLevel": "Apply" }"""));

        await using var db = CreateDb();
        var seeder = new CurriculumSeeder(NullLogger<CurriculumSeeder>.Instance) { DataDirectoryOverride = directory };
        await seeder.SeedAsync(db, CancellationToken.None);

        await File.WriteAllTextAsync(file, KnowledgeSlice(
            """{ "name": "Giải phương trình.", "cognitiveLevel": "Apply", "index": 2 }"""));
        await seeder.SeedAsync(db, CancellationToken.None);

        var kept = await db.CurriculumNodes.SingleAsync(node => node.Code == "kntt.toan.12.ch01.b01.k02");
        kept.Name.Should().Be("Giải phương trình.");
        kept.RequirementLevel.Should().Be("Apply");
        kept.CurriculumNodeId.Should().Be(CurriculumSeeder.IdFromCode("kntt.toan.12.ch01.b01.k02"));
        var junk = await db.CurriculumNodes.IgnoreQueryFilters().SingleAsync(node => node.Code == "kntt.toan.12.ch01.b01.k01");
        junk.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task SeedAsync_RejectsKnowledgeIndexOutOfOrder()
    {
        var directory = Path.Combine(Path.GetTempPath(), "tuteclass-curriculum-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "kntt", "toan"));
        await File.WriteAllTextAsync(Path.Combine(directory, "kntt", "toan", "12.json"), KnowledgeSlice(
            """{ "name": "A", "index": 3 }, { "name": "B", "index": 2 }"""));

        await using var db = CreateDb();
        var seeder = new CurriculumSeeder(NullLogger<CurriculumSeeder>.Instance) { DataDirectoryOverride = directory };
        var act = () => seeder.SeedAsync(db, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public void ShippedCatalog_OmitsPhysicsGrade2_AndIncludesMathGrade12()
    {
        var directory = CurriculumSeeder.LocateDataDirectory();
        Directory.Exists(directory).Should().BeTrue();
        File.Exists(Path.Combine(directory, "kntt", "vat-ly", "2.json")).Should().BeFalse();
        var math = File.ReadAllText(Path.Combine(directory, "kntt", "toan", "12.json"));
        math.Should().Contain("đạo hàm");
    }

    [Fact]
    public async Task Catalog_ReturnsEmptyPhysicsGrade2_MathTree_AndRejectsMismatchedKnowledge()
    {
        await using var db = CreateDb();
        db.TextbookSeries.Add(new TextbookSeries
        {
            TextbookSeriesId = SeedConstants.TextbookSeriesKnttId,
            Code = "kntt",
            Name = "Kết nối tri thức với cuộc sống",
            SortOrder = 1,
            CreatedAt = DateTime.UtcNow
        });
        var chapterId = Guid.NewGuid();
        var lessonId = Guid.NewGuid();
        var knowledgeId = Guid.NewGuid();
        db.CurriculumNodes.AddRange(
            Node(chapterId, null, CurriculumNodeType.Chapter, "Chương đạo hàm", 1, SeedConstants.SubjectToanId, "Grade12"),
            Node(lessonId, chapterId, CurriculumNodeType.Lesson, "Tính đơn điệu", 1, SeedConstants.SubjectToanId, "Grade12"),
            Node(knowledgeId, lessonId, CurriculumNodeType.Knowledge, "Dấu của đạo hàm", 1, SeedConstants.SubjectToanId, "Grade12", "Nhận biết chiều biến thiên."),
            Node(Guid.NewGuid(), chapterId, CurriculumNodeType.Lesson, "Lesson 4", 2, SeedConstants.SubjectToanId, "Grade12"),
            Node(Guid.NewGuid(), null, CurriculumNodeType.Chapter, "Chương rỗng", 2, SeedConstants.SubjectToanId, "Grade12"));
        await db.SaveChangesAsync();

        var catalog = new CurriculumCatalogService(new CurriculumRepository(db));

        var physicsSeries = await catalog.ListSeriesAsync(SeedConstants.SubjectLyId, "Grade2", CancellationToken.None);
        physicsSeries.Should().BeEmpty();

        var tree = await catalog.GetTreeAsync(SeedConstants.SubjectToanId, "12", SeedConstants.TextbookSeriesKnttId, CancellationToken.None);
        tree.Chapters.Should().ContainSingle(chapter => chapter.Name == "Chương đạo hàm");
        tree.Chapters[0].Lessons.Should().ContainSingle("a lesson without knowledge is hidden");
        tree.Chapters[0].Lessons[0].Knowledge.Should().ContainSingle(item => item.NodeId == knowledgeId);

        var act = () => catalog.ResolveKnowledgeAsync(
            SeedConstants.SubjectHoaId,
            "Grade12",
            SeedConstants.TextbookSeriesKnttId,
            [knowledgeId],
            CancellationToken.None);

        var error = (await act.Should().ThrowAsync<BadRequestException>()).Which;
        error.Code.Should().Be("INVALID_TOPICS");
    }

    private static CurriculumNode Node(
        Guid id,
        Guid? parentId,
        CurriculumNodeType type,
        string name,
        int sortOrder,
        Guid subjectId,
        string grade,
        string? requirement = null) => new()
    {
        CurriculumNodeId = id,
        ParentId = parentId,
        SubjectId = subjectId,
        TextbookSeriesId = SeedConstants.TextbookSeriesKnttId,
        GradeLevel = grade,
        NodeType = type,
        Code = id.ToString("N"),
        Name = name,
        Requirement = requirement,
        SortOrder = sortOrder,
        CreatedAt = DateTime.UtcNow
    };

    private static string Slice(string chapterName) =>
        $$"""
        {
          "seriesCode": "kntt",
          "subjectSlug": "toan",
          "grade": 12,
          "programLabel": "Toán",
          "chapters": [
            {
              "name": "{{chapterName}}",
              "lessons": [
                {
                  "name": "Tính đơn điệu",
                  "knowledge": [
                    { "name": "Dấu của đạo hàm", "requirement": "Nhận biết chiều biến thiên." }
                  ]
                }
              ]
            }
          ]
        }
        """;

    private static string KnowledgeSlice(string knowledge) =>
        $$"""
        {
          "seriesCode": "kntt",
          "subjectSlug": "toan",
          "grade": 12,
          "chapters": [ { "name": "Chương 1", "lessons": [ { "name": "Bài 1", "knowledge": [ {{knowledge}} ] } ] } ]
        }
        """;

    private static ApplicationDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }
}
