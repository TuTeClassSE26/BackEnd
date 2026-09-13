using System.Data.Common;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Npgsql;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Interceptors;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Services.Assignments;

// Reuse the existing guarded test database on the configured PostgreSQL port (5434 locally).
public sealed class AssignmentBankPostgresTests(AntiCheatPostgresFixture fixture) : IClassFixture<AntiCheatPostgresFixture>
{
    private sealed record Scenario(Guid UserId, Guid TeacherId, Guid AssignmentId, Guid StudentUserId, Guid ClassId);
    private readonly Mock<IObjectStorageService> storage = new(MockBehavior.Strict);

    private ApplicationDbContext Context(Guid userId, params IInterceptor[] extras)
    {
        var clock = new Mock<IDateTime>();
        clock.SetupGet(c => c.UtcNow).Returns(() => DateTime.UtcNow);
        return fixture.Context([new AuditableEntityInterceptor(MockCurrentUser.CreateAuthenticated(userId).Object, clock.Object), .. extras]);
    }

    private AssignmentService Service(ApplicationDbContext db, Guid userId)
        => AssignmentServiceFactory.Create(MockCurrentUser.CreateAuthenticated(userId).Object,
            new UserRepository(db), new AssignmentRepository(db), classRepository: new ClassRepository(db),
            examImportJobRepository: new ExamImportJobRepository(db), unitOfWork: db, objectStorageService: storage.Object);

    private async Task<Scenario> Seed()
    {
        await using var db = fixture.Context();
        async Task<Role> GetRole(string name)
        {
            var role = await db.Roles.SingleOrDefaultAsync(r => r.RoleName == name);
            if (role is not null) return role;
            role = new Role { RoleName = name };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
            return role;
        }
        var teacherRole = await GetRole(RoleNames.Teacher);
        var studentRole = await GetRole(RoleNames.Student);
        var teacher = new TeacherProfile { User = new User { Role = teacherRole, FullName = "Bank teacher", Email = $"{Guid.NewGuid()}@test.invalid", Status = "Active", Provider = "Local" } };
        var student = new StudentProfile { User = new User { Role = studentRole, FullName = "Bank student", Email = $"{Guid.NewGuid()}@test.invalid", Status = "Active", Provider = "Local" } };
        var subject = new Subject { SubjectName = "Bank test", NormalizedName = Guid.NewGuid().ToString(), Status = "Active" };
        var classroom = new ClassEntity { Teacher = teacher, Subject = subject, ClassName = "Bank test", NormalizedClassName = Guid.NewGuid().ToString(), GradeLevel = "Grade9", Status = "Active", FeeType = "Monthly" };
        classroom.ClassStudents.Add(new ClassStudent { Student = student, Status = "Active", JoinedAt = DateTime.UtcNow });
        var session = new ClassSession { Class = classroom, StartDateTime = DateTime.UtcNow.AddDays(1), EndDateTime = DateTime.UtcNow.AddDays(1).AddHours(1) };
        var option = new AssignmentQuestionOption { Content = "A", OrderIndex = 1, IsCorrect = true };
        var question = new AssignmentQuestion { Content = "Question", QuestionType = "MCQ", Score = 10, OrderIndex = 1, Options = [option] };
        var assignment = new Assignment { Title = "Algebra published", Class = classroom, Session = session, CreatedByTeacher = teacher,
            Status = AssignmentStatuses.Published, IsExam = true, DurationMinutes = 30, TotalScore = 10, Questions = [question],
            Attachments = [new() { FileName = "one.pdf", FileType = "pdf", FileUrl = "https://storage.invalid/one" },
                new() { FileName = "two.pdf", FileType = "pdf", FileUrl = "https://storage.invalid/two" }] };
        var attempt = new AssignmentAttempt { Assignment = assignment, Student = student, StartedAt = DateTime.UtcNow,
            Status = AttemptStatuses.Graded, Score = 10, SubmittedAt = DateTime.UtcNow,
            StudentAnswers = [new() { Question = question, SelectedOption = option, AnswerText = "A", Score = 10 }] };
        var submission = new AssignmentSubmission { Assignment = assignment, Student = student, Content = "Student work", Status = "Graded", SubmittedAt = DateTime.UtcNow,
            Grade = new Grade { Score = 10, MaxScore = 10, GradedByTeacher = teacher, GradedAt = DateTime.UtcNow } };
        var job = new ExamImportJob { Teacher = teacher, Subject = subject, Session = session, ExamName = "Import",
            GradeId = "Grade9", OriginalFileName = "source.pdf", OriginalBucket = "test", OriginalKey = $"imports/{Guid.NewGuid()}/original/source.pdf",
            Status = ExamImportStatus.Published, AssignmentId = assignment.AssignmentId };
        db.AddRange(assignment, attempt, submission, job);
        await db.SaveChangesAsync();
        return new(teacher.UserId, teacher.TeacherId, assignment.AssignmentId, student.UserId, classroom.ClassId);
    }

    private async Task<T> Run<T>(Scenario s, Func<AssignmentService, Task<T>> action)
    {
        await using var db = Context(s.UserId);
        return await action(Service(db, s.UserId));
    }
    private Task<AssignmentFolderDto> Folder(Scenario s, string name, Guid? parent = null)
        => Run(s, svc => svc.CreateAssignmentFolderAsync(name, parent));
    private async Task<Guid> Version(Guid id, bool assignment = false)
    {
        await using var db = fixture.Context();
        return assignment ? await db.Assignments.Where(a => a.AssignmentId == id).Select(a => a.ConcurrencyToken).SingleAsync()
            : await db.AssignmentFolders.Where(f => f.FolderId == id).Select(f => f.ConcurrencyToken).SingleAsync();
    }
    private async Task<BankAssignmentDto> Move(Scenario s, Guid? target)
    {
        var version = await Version(s.AssignmentId, true);
        return await Run(s, svc => svc.MoveBankAssignmentAsync(s.AssignmentId, target, version));
    }

    [PostgresFact]
    public async Task Listing_EligibilityRootSearchPaginationOwnershipAndDeletedClass()
    {
        var s = await Seed();
        var other = await Seed();
        await using (var db = fixture.Context())
        {
            foreach (var status in new[] { AssignmentStatuses.Draft, AssignmentStatuses.Closed, AssignmentStatuses.Published })
                db.Assignments.Add(new Assignment { ClassId = s.ClassId, CreatedByTeacherId = s.TeacherId, Title = "Algebra " + status, Status = status });
            db.Assignments.Add(new Assignment { ClassId = s.ClassId, CreatedByTeacherId = s.TeacherId, Title = "Removed", Status = AssignmentStatuses.Published, IsRemovedFromBank = true });
            db.Assignments.Add(new Assignment { ClassId = s.ClassId, CreatedByTeacherId = s.TeacherId, Title = "Deleted", Status = AssignmentStatuses.Published, IsDeleted = true });
            await db.SaveChangesAsync();
        }
        var page = await Run(s, svc => svc.GetAssignmentBankAsync(null, "ALGEBRA", 1, 2));
        page.TotalCount.Should().Be(3);
        page.Items.Should().HaveCount(2);
        (await Run(s, svc => svc.GetAssignmentBankAsync(null, "algebra", 2, 2))).Items.Should().ContainSingle();
        page.Items.Should().NotContain(a => a.AssignmentId == other.AssignmentId);
        var folder = await Folder(s, "A");
        await Move(s, folder.FolderId);
        (await Run(s, svc => svc.GetAssignmentBankAsync(null, null))).TotalCount.Should().Be(2);
        (await Run(s, svc => svc.GetAssignmentBankAsync(folder.FolderId, null))).Items.Should().ContainSingle();
        await using (var db = fixture.Context())
        {
            (await db.Classes.SingleAsync(c => c.ClassId == s.ClassId)).IsDeleted = true;
            await db.SaveChangesAsync();
        }
        (await Run(s, svc => svc.GetAssignmentBankAsync(folder.FolderId, null))).Items.Should().ContainSingle();
    }

    [PostgresFact]
    public async Task FolderTree_MoveBreadcrumbsCountsAndCycleProtection()
    {
        var s = await Seed();
        var a = await Folder(s, "A");
        var x = await Folder(s, "X", a.FolderId);
        var y = await Folder(s, "Y", x.FolderId);
        var b = await Folder(s, "B");
        await Move(s, y.FolderId);
        var listing = await Run(s, svc => svc.GetAssignmentFoldersAsync(null));
        listing.Items.Single(f => f.FolderId == a.FolderId).SubtreeAssignmentCount.Should().Be(1);
        listing.Items.Single(f => f.FolderId == a.FolderId).DescendantFolderCount.Should().Be(2);
        (await Run(s, svc => svc.GetAssignmentFoldersAsync(y.FolderId))).Breadcrumbs.Select(f => f.Name).Should().Equal("A", "X", "Y");
        var aVersion = await Version(a.FolderId);
        await Assert.ThrowsAsync<ConflictException>(() => Run(s, svc => svc.MoveAssignmentFolderAsync(a.FolderId, y.FolderId, aVersion)));
        var xVersion = await Version(x.FolderId);
        await Run(s, svc => svc.MoveAssignmentFolderAsync(x.FolderId, b.FolderId, xVersion));
        (await Run(s, svc => svc.GetAssignmentFoldersAsync(y.FolderId))).Breadcrumbs.Select(f => f.Name).Should().Equal("B", "X", "Y");
        await using var db = fixture.Context();
        (await db.Assignments.SingleAsync(v => v.AssignmentId == s.AssignmentId)).FolderId.Should().Be(y.FolderId);
        var fresh = await Version(x.FolderId);
        await Run(s, svc => svc.MoveAssignmentFolderAsync(x.FolderId, null, fresh));
        (await Run(s, svc => svc.GetAssignmentFoldersAsync(y.FolderId))).Breadcrumbs.Select(f => f.Name).Should().Equal("X", "Y");
    }

    [PostgresFact]
    public async Task Names_AreNormalizedScopedToParent_AndReusableAfterDelete()
    {
        var s = await Seed();
        var a = await Folder(s, " A ");
        a.Name.Should().Be("A");
        await Assert.ThrowsAsync<ConflictException>(() => Folder(s, "a"));
        var x = await Folder(s, "a", a.FolderId);
        await Assert.ThrowsAsync<ConflictException>(() => Folder(s, "A", a.FolderId));
        await Assert.ThrowsAsync<BadRequestException>(() => Folder(s, "   "));
        await Assert.ThrowsAsync<BadRequestException>(() => Folder(s, new string('x', 256)));
        var rename = await Run(s, svc => svc.RenameAssignmentFolderAsync(x.FolderId, "Renamed", x.ConcurrencyToken));
        rename.ConcurrencyToken.Should().NotBe(x.ConcurrencyToken);
        var version = await Version(a.FolderId);
        await Run(s, svc => svc.DeleteAssignmentFolderAsync(a.FolderId, FolderDeleteModes.RemoveFromBank, version));
        (await Folder(s, "A")).FolderId.Should().NotBe(a.FolderId);
    }

    [PostgresFact]
    public async Task CrossTeacherAndStudentAccess_AreRejected_ForAllMutations()
    {
        var s = await Seed();
        var other = await Seed();
        var a = await Folder(s, "A");
        var b = await Folder(other, "B");
        await Assert.ThrowsAsync<ForbiddenException>(() => Run(s, svc => svc.GetAssignmentFoldersAsync(b.FolderId)));
        await Assert.ThrowsAsync<ForbiddenException>(() => Run(s, svc => svc.GetAssignmentBankAsync(b.FolderId, null)));
        await Assert.ThrowsAsync<ForbiddenException>(() => Folder(s, "X", b.FolderId));
        await Assert.ThrowsAsync<ForbiddenException>(() => Run(s, svc => svc.RenameAssignmentFolderAsync(b.FolderId, "x", b.ConcurrencyToken)));
        await Assert.ThrowsAsync<ForbiddenException>(() => Run(s, svc => svc.DeleteAssignmentFolderAsync(b.FolderId, FolderDeleteModes.RemoveFromBank, b.ConcurrencyToken)));
        await Assert.ThrowsAsync<ForbiddenException>(() => Run(s, svc => svc.MoveAssignmentFolderAsync(a.FolderId, b.FolderId, a.ConcurrencyToken)));
        await Assert.ThrowsAsync<ForbiddenException>(() => Run(s, svc => svc.MoveAssignmentFolderAsync(b.FolderId, a.FolderId, b.ConcurrencyToken)));
        await Assert.ThrowsAsync<ForbiddenException>(() => Move(s, b.FolderId));
        var foreignVersion = await Version(other.AssignmentId, true);
        await Assert.ThrowsAsync<ForbiddenException>(() => Run(s, svc => svc.MoveBankAssignmentAsync(other.AssignmentId, a.FolderId, foreignVersion)));
        await using var db = fixture.Context();
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(db, s.StudentUserId).GetAssignmentBankAsync(null, null));
    }

    [PostgresFact]
    public async Task DeleteOnly_PromotesDirectChildrenAndAssignments_PreservesSubtree()
    {
        var s = await Seed();
        var a = await Folder(s, "A");
        var x = await Folder(s, "X", a.FolderId);
        var y = await Folder(s, "Y", x.FolderId);
        await Move(s, x.FolderId);
        var version = await Version(x.FolderId);
        var result = await Run(s, svc => svc.DeleteAssignmentFolderAsync(x.FolderId, FolderDeleteModes.MoveToRoot, version));
        result.DestinationFolderId.Should().Be(a.FolderId);
        result.DeletedFolderCount.Should().Be(1);
        await using var db = fixture.Context();
        (await db.AssignmentFolders.SingleAsync(f => f.FolderId == y.FolderId)).ParentFolderId.Should().Be(a.FolderId);
        var assignment = await db.Assignments.SingleAsync(v => v.AssignmentId == s.AssignmentId);
        assignment.FolderId.Should().Be(a.FolderId);
        assignment.IsRemovedFromBank.Should().BeFalse();
        (await db.AssignmentFolders.IgnoreQueryFilters().SingleAsync(f => f.FolderId == x.FolderId)).IsDeleted.Should().BeTrue();
        var parentVersion = await Version(a.FolderId);
        await Run(s, svc => svc.DeleteAssignmentFolderAsync(a.FolderId, FolderDeleteModes.MoveToRoot, parentVersion));
        (await Run(s, svc => svc.GetAssignmentBankAsync(null, null))).Items.Should().ContainSingle();
    }

    [PostgresFact]
    public async Task DeleteOnly_NameCollisionRollsBack_ButChildCanReuseDeletedParentName()
    {
        var s = await Seed();
        var existing = await Folder(s, "Y");
        var x = await Folder(s, "X");
        await Folder(s, "Y", x.FolderId);
        var version = await Version(x.FolderId);
        await Assert.ThrowsAsync<ConflictException>(() => Run(s, svc => svc.DeleteAssignmentFolderAsync(x.FolderId, FolderDeleteModes.MoveToRoot, version)));
        await Run(s, svc => svc.DeleteAssignmentFolderAsync(existing.FolderId, FolderDeleteModes.MoveToRoot, existing.ConcurrencyToken));
        var sameName = await Folder(s, "X", x.FolderId);
        version = await Version(x.FolderId);
        await Run(s, svc => svc.DeleteAssignmentFolderAsync(x.FolderId, FolderDeleteModes.MoveToRoot, version));
        (await Run(s, svc => svc.GetAssignmentFoldersAsync(null))).Items.Should().Contain(f => f.FolderId == sameName.FolderId);
    }

    private async Task<string> BusinessSnapshot(Scenario s)
    {
        await using var db = fixture.Context();
        var a = await db.Assignments.SingleAsync(a => a.AssignmentId == s.AssignmentId);
        return JsonSerializer.Serialize(new {
            a.AssignmentId, a.CreatedByTeacherId, a.ClassId, a.SessionId, a.LessonId, a.Title, a.Description, a.Status, a.IsDeleted,
            Questions = await db.AssignmentQuestions.Where(q => q.AssignmentId == s.AssignmentId).Select(q => new { q.QuestionId, q.Content, q.Score, q.IsDeleted }).ToListAsync(),
            Options = await db.AssignmentQuestionOptions.Where(o => o.Question.AssignmentId == s.AssignmentId).Select(o => new { o.OptionId, o.Content, o.IsCorrect }).ToListAsync(),
            Attempts = await db.AssignmentAttempts.Where(t => t.AssignmentId == s.AssignmentId).Select(t => new { t.AttemptId, t.Status, t.Score, t.SubmittedAt }).ToListAsync(),
            Answers = await db.StudentAnswers.Where(t => t.Attempt.AssignmentId == s.AssignmentId).Select(t => new { t.AnswerId, t.AnswerText, t.Score }).ToListAsync(),
            Submissions = await db.AssignmentSubmissions.Where(t => t.AssignmentId == s.AssignmentId).Select(t => new { t.SubmissionId, t.Content, t.Status }).ToListAsync(),
            Grades = await db.Grades.Where(t => t.Submission.AssignmentId == s.AssignmentId).Select(t => new { t.GradeId, t.Score }).ToListAsync(),
            Attachments = await db.AssignmentAttachments.Where(t => t.AssignmentId == s.AssignmentId).OrderBy(t => t.AttachmentId).Select(t => new { t.AttachmentId, t.FileUrl, t.FileName }).ToListAsync(),
            Jobs = await db.ExamImportJobs.Where(t => t.AssignmentId == s.AssignmentId).Select(t => new { t.JobId, t.AssignmentId, t.OriginalBucket, t.OriginalKey, t.Status }).ToListAsync()
        });
    }

    [PostgresFact]
    public async Task RemoveTree_OnlyAffectsBank_PreservesLearningFilesAndPublishRetry()
    {
        var s = await Seed();
        var before = await BusinessSnapshot(s);
        var a = await Folder(s, "A");
        var x = await Folder(s, "X", a.FolderId);
        await Move(s, x.FolderId);
        (await BusinessSnapshot(s)).Should().Be(before);
        var version = await Version(a.FolderId);
        var result = await Run(s, svc => svc.DeleteAssignmentFolderAsync(a.FolderId, FolderDeleteModes.RemoveFromBank, version));
        result.AffectedAssignmentCount.Should().Be(1);
        result.DeletedFolderCount.Should().Be(2);
        (await BusinessSnapshot(s)).Should().Be(before);
        (await Run(s, svc => svc.GetAssignmentBankAsync(null, "Algebra"))).TotalCount.Should().Be(0);
        (await Run(s, svc => svc.GetAssignmentFoldersAsync(null))).Items.Should().BeEmpty();
        (await Run(s, svc => svc.GetTeacherAssignmentsByClassAsync(s.ClassId))).Should().ContainSingle();
        await using var db = fixture.Context();
        var assignment = await db.Assignments.SingleAsync(v => v.AssignmentId == s.AssignmentId);
        assignment.IsRemovedFromBank.Should().BeTrue();
        assignment.FolderId.Should().BeNull();
        assignment.BankRemovedByUserId.Should().Be(s.UserId);
        assignment.BankRemovedAt.Should().NotBeNull();
        await Assert.ThrowsAsync<ConflictException>(() => Move(s, null));
        (await Service(db, s.StudentUserId).GetExamDetailAsync(s.AssignmentId)).Should().NotBeNull();
        var job = await db.ExamImportJobs.SingleAsync(j => j.AssignmentId == s.AssignmentId);
        await Service(db, s.UserId).PublishExamAsync(job.JobId, new(job.SessionId, DateTime.UtcNow.AddDays(1), 30));
        (await Run(s, svc => svc.GetAssignmentBankAsync(null, null))).TotalCount.Should().Be(0);
        storage.VerifyNoOtherCalls();
    }

    [PostgresFact]
    public async Task DeleteAll_HandlesMoreThanOnePage_AndDetachesSystemDeletedRecords()
    {
        var s = await Seed();
        var folder = await Folder(s, "Large");
        await using (var db = fixture.Context())
        {
            for (var i = 0; i < 125; i++) db.Assignments.Add(new Assignment { ClassId = s.ClassId, CreatedByTeacherId = s.TeacherId,
                Title = "Bulk " + i, Status = AssignmentStatuses.Published, FolderId = folder.FolderId, IsDeleted = i == 124 });
            await db.SaveChangesAsync();
        }
        var result = await Run(s, svc => svc.DeleteAssignmentFolderAsync(folder.FolderId, FolderDeleteModes.RemoveFromBank, folder.ConcurrencyToken));
        result.AffectedAssignmentCount.Should().Be(124);
        await using var check = fixture.Context();
        (await check.Assignments.IgnoreQueryFilters().CountAsync(a => a.FolderId == folder.FolderId)).Should().Be(0);
        (await check.Assignments.IgnoreQueryFilters().CountAsync(a => a.CreatedByTeacherId == s.TeacherId && a.IsRemovedFromBank)).Should().Be(125);
    }

    private sealed class FailAfterSave : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Injected failure after database writes.");
    }

    [PostgresFact]
    public async Task DeleteFailure_RollsBackFoldersMembershipAndVersions()
    {
        foreach (var mode in new[] { FolderDeleteModes.MoveToRoot, FolderDeleteModes.RemoveFromBank })
        {
            var s = await Seed();
            var a = await Folder(s, "A");
            await Folder(s, "X", a.FolderId);
            await Move(s, a.FolderId);
            var version = await Version(a.FolderId);
            await using (var failing = Context(s.UserId, new FailAfterSave()))
                await Assert.ThrowsAsync<InvalidOperationException>(() => Service(failing, s.UserId).DeleteAssignmentFolderAsync(a.FolderId, mode, version));
            (await Version(a.FolderId)).Should().Be(version);
            (await Run(s, svc => svc.GetAssignmentBankAsync(a.FolderId, null))).TotalCount.Should().Be(1);
            (await Run(s, svc => svc.GetAssignmentFoldersAsync(a.FolderId))).Items.Should().ContainSingle();
        }
    }

    private sealed class LockGate : DbCommandInterceptor
    {
        public TaskCompletionSource Acquired { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("pg_advisory_xact_lock"))
            {
                Acquired.TrySetResult();
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            }
            return result;
        }
    }

    private async Task Race(Scenario s, Func<AssignmentService, Task> first, Func<AssignmentService, Task> second)
    {
        var gate = new LockGate();
        await using var firstDb = Context(s.UserId, gate);
        await using var secondDb = Context(s.UserId);
        var a = first(Service(firstDb, s.UserId));
        await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(20));
        var b = second(Service(secondDb, s.UserId));
        try
        {
            await using var connection = new NpgsqlConnection(fixture.ConnectionString);
            await connection.OpenAsync();
            var blocked = false;
            for (var i = 0; i < 100 && !blocked; i++)
            {
                await using var command = new NpgsqlCommand("SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND cardinality(pg_blocking_pids(pid)) > 0 AND query LIKE '%pg_advisory_xact_lock%'", connection);
                blocked = Convert.ToInt64(await command.ExecuteScalarAsync()) > 0;
                if (!blocked) await Task.Delay(25);
            }
            blocked.Should().BeTrue("the second connection must wait on a real PostgreSQL lock");
        }
        finally { gate.Release.TrySetResult(); }
        await Task.WhenAll(a, b).WaitAsync(TimeSpan.FromSeconds(20));
    }

    [PostgresFact]
    public async Task ConcurrentMoves_OnlyFirstVersionWins()
    {
        var s = await Seed();
        var a = await Folder(s, "A");
        var b = await Folder(s, "B");
        var version = await Version(s.AssignmentId, true);
        await Race(s, svc => svc.MoveBankAssignmentAsync(s.AssignmentId, a.FolderId, version),
            async svc => { await Assert.ThrowsAsync<ConflictException>(() => svc.MoveBankAssignmentAsync(s.AssignmentId, b.FolderId, version)); });
        (await Run(s, svc => svc.GetAssignmentBankAsync(a.FolderId, null))).TotalCount.Should().Be(1);
    }

    [PostgresFact]
    public async Task ConcurrentFolderMoves_CannotCreateCycle()
    {
        var s = await Seed();
        var a = await Folder(s, "A");
        var b = await Folder(s, "B");
        await Race(s, svc => svc.MoveAssignmentFolderAsync(a.FolderId, b.FolderId, a.ConcurrencyToken),
            async svc => { await Assert.ThrowsAsync<ConflictException>(() => svc.MoveAssignmentFolderAsync(b.FolderId, a.FolderId, b.ConcurrencyToken)); });
        (await Run(s, svc => svc.GetAssignmentFoldersAsync(a.FolderId))).Breadcrumbs.Select(f => f.Name).Should().Equal("B", "A");
    }

    [PostgresFact]
    public async Task ConcurrentCreateSameName_OneFolderOnly()
    {
        var s = await Seed();
        await Race(s, svc => svc.CreateAssignmentFolderAsync("A", null),
            async svc => { await Assert.ThrowsAsync<ConflictException>(() => svc.CreateAssignmentFolderAsync("a", null)); });
        (await Run(s, svc => svc.GetAssignmentFoldersAsync(null))).Items.Should().ContainSingle();
    }

    [PostgresFact]
    public async Task MoveFirst_InvalidatesDeleteConfirmation_IncludingAncestor()
    {
        var s = await Seed();
        var a = await Folder(s, "A");
        var x = await Folder(s, "X", a.FolderId);
        var version = await Version(a.FolderId);
        var assignmentVersion = await Version(s.AssignmentId, true);
        await Race(s, svc => svc.MoveBankAssignmentAsync(s.AssignmentId, x.FolderId, assignmentVersion),
            async svc => { await Assert.ThrowsAsync<ConflictException>(() => svc.DeleteAssignmentFolderAsync(a.FolderId, FolderDeleteModes.RemoveFromBank, version)); });
        (await Run(s, svc => svc.GetAssignmentBankAsync(x.FolderId, null))).TotalCount.Should().Be(1);
    }

    [PostgresFact]
    public async Task DeleteFirst_RejectsMoveIntoDeletedFolder_AndSecondDelete()
    {
        var s = await Seed();
        var a = await Folder(s, "A");
        var assignmentVersion = await Version(s.AssignmentId, true);
        await Race(s, svc => svc.DeleteAssignmentFolderAsync(a.FolderId, FolderDeleteModes.RemoveFromBank, a.ConcurrencyToken),
            async svc => { await Assert.ThrowsAsync<NotFoundException>(() => svc.MoveBankAssignmentAsync(s.AssignmentId, a.FolderId, assignmentVersion)); });
        await Assert.ThrowsAsync<NotFoundException>(() => Run(s, svc => svc.DeleteAssignmentFolderAsync(a.FolderId, FolderDeleteModes.RemoveFromBank, a.ConcurrencyToken)));
        (await Run(s, svc => svc.GetAssignmentBankAsync(null, null))).TotalCount.Should().Be(1);
    }

    [PostgresFact]
    public async Task DeleteFirst_RejectsMoveOutOfRemovedTree()
    {
        var s = await Seed();
        var a = await Folder(s, "A");
        var x = await Folder(s, "X", a.FolderId);
        await Move(s, x.FolderId);
        var version = await Version(a.FolderId);
        var assignmentVersion = await Version(s.AssignmentId, true);
        await Race(s, svc => svc.DeleteAssignmentFolderAsync(a.FolderId, FolderDeleteModes.RemoveFromBank, version),
            async svc => { await Assert.ThrowsAsync<ConflictException>(() => svc.MoveBankAssignmentAsync(s.AssignmentId, null, assignmentVersion)); });
        (await Run(s, svc => svc.GetAssignmentBankAsync(null, null))).Items.Should().BeEmpty();
    }

    [PostgresFact]
    public async Task Validation_NoOpMovesAndSystemDeletedDestinations()
    {
        var s = await Seed();
        var a = await Folder(s, "A");
        await Assert.ThrowsAsync<BadRequestException>(() => Run(s, svc => svc.DeleteAssignmentFolderAsync(a.FolderId, "DELETE_SYSTEM", a.ConcurrencyToken)));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(s, svc => svc.RenameAssignmentFolderAsync(a.FolderId, "B", Guid.Empty)));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(s, svc => svc.GetAssignmentBankAsync(null, null, 0)));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(s, svc => svc.GetAssignmentBankAsync(Guid.Empty, null)));
        var version = await Version(s.AssignmentId, true);
        (await Run(s, svc => svc.MoveBankAssignmentAsync(s.AssignmentId, null, version))).ConcurrencyToken.Should().Be(version);
        await using (var db = fixture.Context())
        {
            (await db.Assignments.SingleAsync(v => v.AssignmentId == s.AssignmentId)).Status = AssignmentStatuses.Draft;
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<ConflictException>(() => Move(s, a.FolderId));
        await Run(s, svc => svc.DeleteAssignmentFolderAsync(a.FolderId, FolderDeleteModes.MoveToRoot, a.ConcurrencyToken));
        await Assert.ThrowsAsync<NotFoundException>(() => Folder(s, "X", a.FolderId));
        await Assert.ThrowsAsync<NotFoundException>(() => Run(s, svc => svc.GetAssignmentBankAsync(a.FolderId, null)));
    }

    [PostgresFact]
    public async Task FolderMoveOutFirst_InvalidatesAncestorDelete()
    {
        var s = await Seed();
        var a = await Folder(s, "A");
        var x = await Folder(s, "X", a.FolderId);
        await Move(s, x.FolderId);
        var ancestorVersion = await Version(a.FolderId);
        var childVersion = await Version(x.FolderId);
        await Race(s, svc => svc.MoveAssignmentFolderAsync(x.FolderId, null, childVersion),
            async svc => { await Assert.ThrowsAsync<ConflictException>(() => svc.DeleteAssignmentFolderAsync(a.FolderId, FolderDeleteModes.RemoveFromBank, ancestorVersion)); });
        (await Run(s, svc => svc.GetAssignmentBankAsync(x.FolderId, null))).TotalCount.Should().Be(1);
    }

    [PostgresFact]
    public async Task DeleteTreeFirst_RejectsConcurrentNewChildAndFolderMove()
    {
        var s = await Seed();
        var a = await Folder(s, "A");
        await Race(s, svc => svc.DeleteAssignmentFolderAsync(a.FolderId, FolderDeleteModes.RemoveFromBank, a.ConcurrencyToken),
            async svc => { await Assert.ThrowsAsync<NotFoundException>(() => svc.CreateAssignmentFolderAsync("X", a.FolderId)); });
        var b = await Folder(s, "B");
        var x = await Folder(s, "X", b.FolderId);
        var version = await Version(b.FolderId);
        await Race(s, svc => svc.DeleteAssignmentFolderAsync(b.FolderId, FolderDeleteModes.RemoveFromBank, version),
            async svc => { await Assert.ThrowsAsync<NotFoundException>(() => svc.MoveAssignmentFolderAsync(x.FolderId, null, x.ConcurrencyToken)); });
    }

    [PostgresFact]
    public async Task DatabaseIndexes_ProtectRootAndSiblingNames_AndMigrationBackfillsVersions()
    {
        var s = await Seed();
        var root = await Folder(s, "A");
        await Folder(s, "X", root.FolderId);
        foreach (var parent in new Guid?[] { null, root.FolderId })
        {
            await using var db = fixture.Context();
            var name = parent.HasValue ? "X" : "A";
            db.AssignmentFolders.Add(new AssignmentFolder { TeacherId = s.TeacherId, ParentFolderId = parent, Name = name, NormalizedName = name });
            var error = await Assert.ThrowsAsync<ConflictException>(() => db.SaveChangesAsync());
            error.Code.Should().Be("FOLDER_NAME_CONFLICT");
        }
        await using var read = fixture.Context();
        (await read.Assignments.IgnoreQueryFilters().AnyAsync(a => a.ConcurrencyToken == Guid.Empty)).Should().BeFalse();
    }
}
