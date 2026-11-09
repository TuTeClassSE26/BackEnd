using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TuteClass.Domain.Entities.Curriculum;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence.Seeders;

public sealed class StudentAssessmentDemoSeederTests
{
    [Fact]
    public async Task SeedAsync_CreatesTaggedExamsAndGradedAttemptsForPersonas()
    {
        await using var db = CreateDbContext();
        await SeedCurriculumNodesAsync(db);
        await SeedCompletedSessionWithLessonAsync(db);

        var sut = new StudentAssessmentDemoSeeder(NullLogger<StudentAssessmentDemoSeeder>.Instance);
        await sut.SeedAsync(db, CancellationToken.None);
        await sut.SeedAsync(db, CancellationToken.None);

        var demoAssignments = await db.Assignments
            .Where(a => SeedConstants.SeedAssessmentDemoAssignmentIds.Contains(a.AssignmentId))
            .Include(a => a.Questions)
            .ToListAsync();
        demoAssignments.Should().HaveCount(10);
        demoAssignments.SelectMany(a => a.Questions).Should().OnlyContain(q =>
            q.TagConfirmed && q.CurriculumNodeId.HasValue && q.CognitiveLevel.HasValue);

        var minhAnhAttempts = await db.AssignmentAttempts
            .Where(a =>
                a.StudentId == SeedConstants.Student1ProfileId
                && a.Status == AttemptStatuses.Graded
                && SeedConstants.SeedAssessmentDemoAssignmentIds.Contains(a.AssignmentId))
            .ToListAsync();
        minhAnhAttempts.Should().HaveCount(10);

        var maiChiAttempts = await db.AssignmentAttempts
            .CountAsync(a =>
                a.StudentId == SeedConstants.SharedClassStudents[3].ProfileId
                && SeedConstants.SeedAssessmentDemoAssignmentIds.Contains(a.AssignmentId));
        maiChiAttempts.Should().Be(2);

        var giaHanAttempts = await db.AssignmentAttempts
            .CountAsync(a =>
                a.StudentId == SeedConstants.SharedClassStudents[6].ProfileId
                && SeedConstants.SeedAssessmentDemoAssignmentIds.Contains(a.AssignmentId));
        giaHanAttempts.Should().Be(0);

        var ngocLanAnswers = await db.StudentAnswers
            .Where(a => a.Attempt.StudentId == SeedConstants.SharedClassStudents[1].ProfileId)
            .ToListAsync();
        ngocLanAnswers.Should().NotBeEmpty();
        var ngocLanRatio = ngocLanAnswers.Average(a => (double)(a.Score ?? 0m));
        ngocLanRatio.Should().BeLessThan(0.55);

        (await db.StudentClassNotes.CountAsync()).Should().Be(3);

        var quangHuyAbsent = await db.Attendances.CountAsync(a =>
            a.StudentId == SeedConstants.SharedClassStudents[2].ProfileId
            && a.Status == AttendanceStatus.Absent.ToString());
        quangHuyAbsent.Should().BeGreaterThan(0);
    }

    private static async Task SeedCurriculumNodesAsync(ApplicationDbContext db)
    {
        var codes = new[]
        {
            "cd.toan.9.ch01.b01.k01", "cd.toan.9.ch01.b01.k02", "cd.toan.9.ch01.b01.k03", "cd.toan.9.ch01.b01.k04",
            "cd.toan.9.ch01.b02.k01", "cd.toan.9.ch01.b02.k02", "cd.toan.9.ch01.b02.k03",
            "cd.toan.9.ch01.b03.k01", "cd.toan.9.ch01.b03.k02", "cd.toan.9.ch01.b03.k03",
            "cd.toan.9.ch02.b01.k01", "cd.toan.9.ch02.b01.k02",
            "cd.toan.9.ch02.b02.k01", "cd.toan.9.ch02.b02.k02",
            "cd.toan.9.ch05.b01.k01", "cd.toan.9.ch05.b01.k02", "cd.toan.9.ch05.b02.k01",
            "cd.toan.9.ch06.b01.k01", "cd.toan.9.ch06.b01.k02", "cd.toan.9.ch06.b01.k03",
            "cd.toan.9.ch07.b01.k01", "cd.toan.9.ch07.b01.k02", "cd.toan.9.ch07.b01.k03"
        };

        foreach (var code in codes)
        {
            db.CurriculumNodes.Add(new CurriculumNode
            {
                CurriculumNodeId = CurriculumSeeder.IdFromCode(code),
                TextbookSeriesId = SeedConstants.TextbookSeriesCanhDieuId,
                SubjectId = SeedConstants.SubjectToanId,
                GradeLevel = ClassGradeLevels.Grade9,
                NodeType = CurriculumNodeType.Knowledge,
                Code = code,
                Name = code,
                SortOrder = 1,
                CreatedAt = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync();
    }

    private static async Task SeedCompletedSessionWithLessonAsync(ApplicationDbContext db)
    {
        var sessionId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa99");
        var lessonId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbb99");
        db.ClassSessions.Add(new ClassSession
        {
            SessionId = sessionId,
            ClassId = SeedConstants.ClassToan9Id,
            StartDateTime = DateTime.UtcNow.AddDays(-3),
            EndDateTime = DateTime.UtcNow.AddDays(-3).AddHours(2),
            Status = SessionStatus.Completed.ToString(),
            CreatedAt = DateTime.UtcNow.AddDays(-3)
        });
        db.Lessons.Add(new Lesson
        {
            LessonId = lessonId,
            SessionId = sessionId,
            Title = "Buổi demo attendance",
            CreatedAt = DateTime.UtcNow.AddDays(-3)
        });
        await db.SaveChangesAsync();
    }

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }
}
