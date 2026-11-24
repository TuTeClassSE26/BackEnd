using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Curriculum;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence.Seeders;

public sealed class LearningBankSeederTests
{
    private static readonly string DataPath = Path.Combine(
        AppContext.BaseDirectory, "Persistence", "Seeders", "LearningBank", "data", "kntt-toan-9.json");

    [Fact]
    public async Task SeedAsync_creates_closed_tagged_assignments_that_the_learning_path_bank_uses()
    {
        File.Exists(DataPath).Should().BeTrue("the data file is copied to the output");
        using var file = JsonDocument.Parse(await File.ReadAllTextAsync(DataPath));
        var sources = file.RootElement.GetProperty("sources").EnumerateArray().ToList();
        var questions = sources.SelectMany(s => s.GetProperty("questions").EnumerateArray()).ToList();
        var questionCodes = questions.Select(q => q.GetProperty("knowledgeCode").GetString()!).Distinct().ToList();
        using var cardFile = JsonDocument.Parse(await File.ReadAllTextAsync(CardsPath));
        var cardSpecs = cardFile.RootElement.GetProperty("cards").EnumerateArray().ToList();
        var codes = questionCodes.Concat(cardSpecs.Select(c => c.GetProperty("knowledgeCode").GetString()!)).Distinct().ToList();
        questions.Should().HaveCountGreaterThan(300);
        cardSpecs.Should().HaveCountGreaterThan(150);

        await using var db = CreateDbContext();
        db.Classes.Add(new ClassEntity
        {
            ClassId = SeedConstants.ClassToan9Id, TeacherId = SeedConstants.TeacherProfileId, SubjectId = SeedConstants.SubjectToanId,
            ClassName = "Toán 9A", GradeLevel = ClassGradeLevels.Grade9
        });
        foreach (var code in codes)
        {
            db.CurriculumNodes.Add(new CurriculumNode
            {
                CurriculumNodeId = CurriculumSeeder.IdFromCode(code), TextbookSeriesId = SeedConstants.TextbookSeriesKnttId,
                SubjectId = SeedConstants.SubjectToanId, GradeLevel = ClassGradeLevels.Grade9, NodeType = CurriculumNodeType.Knowledge,
                Code = code, Name = code, SortOrder = 1, CreatedAt = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync();

        var sut = new LearningBankSeeder(NullLogger<LearningBankSeeder>.Instance);
        await sut.SeedAsync(db, CancellationToken.None);
        await sut.SeedAsync(db, CancellationToken.None); // idempotent

        var assignments = await db.Assignments.Include(a => a.Questions).ThenInclude(q => q.Options)
            .Where(a => a.CreatedByTeacherId == SeedConstants.TeacherProfileId)
            .ToListAsync();
        assignments.Should().HaveCount(sources.Count);
        assignments.Should().OnlyContain(a => a.Status == AssignmentStatuses.Closed && a.ClassId == SeedConstants.ClassToan9Id);
        var seeded = assignments.SelectMany(a => a.Questions).Where(q => !q.IsDeleted).ToList();
        seeded.Should().HaveCount(questions.Count);
        seeded.Should().OnlyContain(q => q.TagConfirmed && q.CurriculumNodeId.HasValue && q.CognitiveLevel.HasValue);
        seeded.Where(q => q.QuestionType == "MCQ").Should().OnlyContain(q => q.Options.Count(o => o.IsCorrect) == 1);
        (await db.AssignmentFolders.CountAsync()).Should().Be(1);

        // The learning-path bank sees every question, and every one is playable.
        var candidates = await new LearningPathRepository(db).GetBankQuestionCandidatesAsync(
            SeedConstants.TeacherProfileId, questionCodes.Select(CurriculumSeeder.IdFromCode).ToList(), Guid.NewGuid());
        candidates.Should().HaveCount(questions.Count);
        candidates.Should().OnlyContain(c => LearningContentBuilder.IsUsable(c));

        // Knowledge cards: approved, read back by the learning path, and they make flashcards, matching and blanks.
        (await db.LearningKnowledgeCards.CountAsync(c => c.IsApproved && c.TeacherId == SeedConstants.TeacherProfileId))
            .Should().Be(cardSpecs.Count);

        var lessonNodes = cardSpecs.Select(c => c.GetProperty("knowledgeCode").GetString()!)
            .Where(code => code.StartsWith("kntt.toan.9.ch01.b01.", StringComparison.Ordinal)).Distinct().ToList();
        var lesson = new PlannerLesson(Guid.NewGuid(), "Bài 1", "Chương 1",
            lessonNodes.Select(code => new PlannerKnowledge(CurriculumSeeder.IdFromCode(code), code, null)).ToList());
        var cards = await new LearningPathRepository(db).GetApprovedKnowledgeCardsAsync(
            SeedConstants.TeacherProfileId, lesson.Knowledge.Select(k => k.NodeId).ToList());
        cards.Should().NotBeEmpty();

        var deck = LearningContentBuilder.BuildFlashcards(lesson, 6, cards);
        LearningContentBuilder.UsesCards(deck).Should().BeTrue();
        deck.Cards.Should().OnlyContain(c => c.SourceCardId.HasValue && c.Keyword != null);
        LearningContentBuilder.BuildMatching(lesson, 6, cards).Pairs.Should().HaveCountGreaterThanOrEqualTo(4);
    }

    private static readonly string CardsPath = Path.Combine(
        AppContext.BaseDirectory, "Persistence", "Seeders", "LearningBank", "data", "kntt-toan-9-cards.json");

    private static ApplicationDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
}
