using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

[Collection("anticheat_test")]
public sealed class StemVisualPostgresTests(AntiCheatPostgresFixture fixture)
{
    private async Task<ReviewQuestionIdentity> Seed()
    {
        await using var db = fixture.Context();
        var role = await db.Roles.SingleOrDefaultAsync(x => x.RoleName == RoleNames.Teacher);
        if (role is null) { role = new() { RoleName = RoleNames.Teacher }; db.Add(role); await db.SaveChangesAsync(); }
        var teacher = new TeacherProfile { User = new User { RoleId = role.RoleId, FullName = "STEM test", Email = $"{Guid.NewGuid()}@test.invalid", Status = "Active", Provider = "Local" } };
        var subject = new Subject { SubjectName = "Math", NormalizedName = Guid.NewGuid().ToString(), Status = "Active" };
        var classroom = new ClassEntity { Teacher = teacher, Subject = subject, ClassName = "STEM", NormalizedClassName = Guid.NewGuid().ToString(), GradeLevel = "Grade9", Status = "Active", FeeType = "Monthly" };
        var session = new ClassSession { Class = classroom, StartDateTime = DateTime.UtcNow, EndDateTime = DateTime.UtcNow.AddHours(1) };
        var job = new ExamImportJob { Teacher = teacher, Subject = subject, Session = session, GradeId = "grade_9", ExamName = "STEM", Source = ExamImportSource.AiGenerate };
        db.Add(job); await db.SaveChangesAsync();
        var identity = new ReviewQuestionIdentity { QuestionId = Guid.NewGuid(), AssignmentJobId = job.JobId, SourceSequence = 7, GenerationHash = new string('a', 64) };
        db.Add(identity);
        db.Add(new ReviewQuestionRevision { QuestionId = identity.QuestionId, QuestionVersion = 1, SnapshotHash = new string('b', 64), HashProfile = "stem-snapshot-draft-1", RawQuestionJson = "{}", SnapshotJson = "{}", SnapshotRefJson = "{}", VerificationStatus = "passed" });
        await db.SaveChangesAsync();
        return identity;
    }

    [PostgresFact]
    public async Task DatabaseRejectsBusinessDuplicateMappingIndependentlyOfMessageId()
    {
        var identity = await Seed();
        await using var db = fixture.Context();
        db.Add(new ReviewQuestionIdentity { QuestionId = Guid.NewGuid(), AssignmentJobId = identity.AssignmentJobId, SourceSequence = identity.SourceSequence, GenerationHash = identity.GenerationHash });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        await using var verify = fixture.Context();
        (await verify.Set<ReviewQuestionIdentity>().CountAsync(x => x.AssignmentJobId == identity.AssignmentJobId && x.SourceSequence == 7)).Should().Be(1);
    }

    [PostgresFact]
    public async Task ConcurrentReservationCountersUseCas()
    {
        var seeded = await Seed();
        await using var first = fixture.Context(); await using var second = fixture.Context();
        var a = await first.Set<ReviewQuestionIdentity>().SingleAsync(x => x.QuestionId == seeded.QuestionId);
        var b = await second.Set<ReviewQuestionIdentity>().SingleAsync(x => x.QuestionId == seeded.QuestionId);
        a.NextVisualVersion++; a.ConcurrencyToken = Guid.NewGuid();
        b.NextVisualVersion++; b.ConcurrencyToken = Guid.NewGuid();
        await first.SaveChangesAsync();
        await Assert.ThrowsAsync<TransactionConflictException>(() => second.SaveChangesAsync());
        await using var verify = fixture.Context();
        (await verify.Set<ReviewQuestionIdentity>().SingleAsync(x => x.QuestionId == seeded.QuestionId)).NextVisualVersion.Should().Be(2);
    }

    [PostgresFact]
    public async Task RevisionAndReservationRollbackTogether_AndRejectAuditColumnsExist()
    {
        var seeded = await Seed();
        await using (var db = fixture.Context())
        {
            await using var tx = await db.BeginTransactionAsync();
            db.Add(new ReviewQuestionRevision { QuestionId = seeded.QuestionId, QuestionVersion = 2, SnapshotHash = new string('c', 64), HashProfile = "stem-snapshot-draft-1", SnapshotJson = "{}", RawQuestionJson = "{}", SnapshotRefJson = "{}", VerificationStatus = "passed" });
            var op = new VisualOperation { OperationId = Guid.NewGuid(), VisualJobId = Guid.NewGuid(), AssignmentJobId = seeded.AssignmentJobId, QuestionId = seeded.QuestionId,
                QuestionVersion = 2, VisualId = seeded.VisualId, VisualVersion = 1, SourceSequence = 7, IdempotencyKey = Guid.NewGuid().ToString(), DeadlineAt = DateTime.UtcNow.AddMinutes(10) };
            db.Add(op); db.Add(new VisualCandidate { OperationId = op.OperationId, Status = "REJECTED", RejectedByUserId = Guid.NewGuid(), RejectedAt = DateTime.UtcNow });
            await db.SaveChangesAsync(); await tx.RollbackAsync();
        }
        await using var verify = fixture.Context();
        (await verify.Set<ReviewQuestionRevision>().CountAsync(x => x.QuestionId == seeded.QuestionId)).Should().Be(1);
        (await verify.Set<VisualOperation>().CountAsync(x => x.QuestionId == seeded.QuestionId)).Should().Be(0);
    }
}
