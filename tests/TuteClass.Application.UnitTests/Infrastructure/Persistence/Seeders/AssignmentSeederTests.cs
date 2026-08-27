using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence.Seeders;

public sealed class AssignmentSeederTests
{
    [Fact]
    public async Task SeedAsync_CreatesPublishedMcqExam()
    {
        await using var db = CreateDbContext();
        var sut = new AssignmentSeeder(NullLogger<AssignmentSeeder>.Instance);

        await sut.SeedAsync(db, CancellationToken.None);

        var exam = await db.Assignments
            .Include(a => a.Questions)
            .ThenInclude(q => q.Options)
            .SingleAsync(a => a.AssignmentId == SeedConstants.SeedPublishedExamId);

        exam.IsExam.Should().BeTrue();
        exam.Status.Should().Be(AssignmentStatuses.Published);
        exam.ClassId.Should().Be(SeedConstants.ClassToan9Id);
        exam.DurationMinutes.Should().Be(45);
        exam.TotalScore.Should().Be(3.0m);
        exam.Questions.Should().HaveCount(3);
        exam.Questions.SelectMany(q => q.Options).Should().HaveCount(12);
        exam.Questions.SelectMany(q => q.Options).Count(o => o.IsCorrect).Should().Be(3);
    }

    [Fact]
    public async Task SeedAsync_RunTwice_DoesNotDuplicateData()
    {
        await using var db = CreateDbContext();
        var sut = new AssignmentSeeder(NullLogger<AssignmentSeeder>.Instance);

        await sut.SeedAsync(db, CancellationToken.None);
        await sut.SeedAsync(db, CancellationToken.None);

        (await db.Assignments.CountAsync()).Should().Be(1);
        (await db.AssignmentQuestions.CountAsync()).Should().Be(3);
        (await db.AssignmentQuestionOptions.CountAsync()).Should().Be(12);
    }

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }
}
