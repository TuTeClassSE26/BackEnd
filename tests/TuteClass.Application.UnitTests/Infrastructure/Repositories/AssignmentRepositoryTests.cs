using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Repositories;

public sealed class AssignmentRepositoryTests
{
    [Fact]
    public async Task GetTeacherAssignmentsByClassAsync_LinksReviewRequiredJobByAssignmentId()
    {
        await using var context = CreateDbContext();
        var repository = new AssignmentRepository(context);

        var classId = Guid.NewGuid();
        var draftId = Guid.NewGuid();
        var reviewJobId = Guid.NewGuid();
        var publishedJobId = Guid.NewGuid();
        var otherAssignmentId = Guid.NewGuid();

        context.Assignments.Add(new Assignment
        {
            AssignmentId = draftId,
            ClassId = classId,
            Title = "Draft",
            Status = AssignmentStatuses.Draft,
            CreatedAt = DateTime.UtcNow
        });

        context.ExamImportJobs.AddRange(
            new ExamImportJob
            {
                JobId = reviewJobId,
                TeacherId = Guid.NewGuid(),
                ExamName = "Review",
                SubjectId = Guid.NewGuid(),
                GradeId = ClassGradeLevels.Grade9,
                SessionId = Guid.NewGuid(),
                OriginalFileName = "review.pdf",
                Status = ExamImportStatus.ReviewRequired,
                AssignmentId = draftId
            },
            new ExamImportJob
            {
                JobId = publishedJobId,
                TeacherId = Guid.NewGuid(),
                ExamName = "Published job for other assignment",
                SubjectId = Guid.NewGuid(),
                GradeId = ClassGradeLevels.Grade9,
                SessionId = Guid.NewGuid(),
                OriginalFileName = "published.pdf",
                Status = ExamImportStatus.Published,
                AssignmentId = otherAssignmentId
            });

        await context.SaveChangesAsync();

        var result = await repository.GetTeacherAssignmentsByClassAsync(classId);

        result.Assignments.Should().ContainSingle(a => a.AssignmentId == draftId);
        result.ImportJobIdByAssignmentId.Should().ContainKey(draftId)
            .WhoseValue.Should().Be(reviewJobId);
        result.ImportJobIdByAssignmentId.Values.Should().NotContain(publishedJobId);
    }

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }
}
