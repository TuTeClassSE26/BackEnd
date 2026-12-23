using System.Data.Common;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Npgsql;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("SKIP_POSTGRES_TESTS") == "1")
            Skip = "PostgreSQL integration tests explicitly disabled by SKIP_POSTGRES_TESTS=1.";
    }
}

public sealed class AntiCheatPostgresFixture : IAsyncLifetime
{
    public string ConnectionString => LocalIntegrationSettings.AntiCheatConnection;
    public ApplicationDbContext Context(params IInterceptor[] interceptors)
        => new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(ConnectionString, o => o.UseVector())
            .AddInterceptors(interceptors).Options);

    public async Task InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable("SKIP_POSTGRES_TESTS") == "1") return;
        // Never migrate an application/production database from this fixture.
        var database = new NpgsqlConnectionStringBuilder(ConnectionString).Database;
        if (database is null || !database.StartsWith("anticheat_test", StringComparison.Ordinal))
            throw new InvalidOperationException("Integration tests require a database named anticheat_test*.");
        await using var db = Context();
        await PostgresMigrationGate.MigrateAsync(db);
    }

    public Task DisposeAsync() => Task.CompletedTask;
}

[CollectionDefinition("anticheat_test")]
public sealed class AntiCheatPostgresCollection : ICollectionFixture<AntiCheatPostgresFixture>;

[Collection("anticheat_test")]
public sealed class AntiCheatPostgresTests(AntiCheatPostgresFixture fixture)
{
    private sealed record Scenario(Guid UserId, Guid StudentId, Guid AssignmentId, Guid AttemptId, Guid QuestionId, Guid OptionId);

    private async Task<Scenario> Seed(bool essay = false, bool start = true)
    {
        await using var db = fixture.Context();
        async Task<Role> RoleFor(string name)
        {
            var role = await db.Roles.SingleOrDefaultAsync(r => r.RoleName == name);
            if (role is not null) return role;
            role = new Role { RoleName = name };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
            return role;
        }
        var studentRole = await RoleFor(RoleNames.Student);
        var teacherRole = await RoleFor(RoleNames.Teacher);
        var student = new StudentProfile { User = new User { Role = studentRole, FullName = "Test student", Email = $"{Guid.NewGuid()}@test.invalid", Status = "Active", Provider = "Local" } };
        var teacher = new TeacherProfile { User = new User { Role = teacherRole, FullName = "Test teacher", Email = $"{Guid.NewGuid()}@test.invalid", Status = "Active", Provider = "Local" } };
        var subject = new Subject { SubjectName = "Test", NormalizedName = Guid.NewGuid().ToString(), Status = "Active" };
        var classroom = new ClassEntity { Teacher = teacher, Subject = subject, ClassName = "Test", NormalizedClassName = Guid.NewGuid().ToString(), GradeLevel = "Grade9", Status = "Active", FeeType = "Monthly" };
        classroom.ClassStudents.Add(new ClassStudent { Student = student, Status = ClassStudentStatus.Active.ToString(), JoinedAt = DateTime.UtcNow });
        var question = new AssignmentQuestion { Content = "Question", QuestionType = essay ? "ESSAY" : "MCQ", Score = 10, OrderIndex = 1 };
        var option = new AssignmentQuestionOption { Content = "Correct", IsCorrect = true, OrderIndex = 1 };
        if (!essay) question.Options.Add(option);
        var assignment = new Assignment { Title = "Anti-cheat test", Class = classroom, CreatedByTeacher = teacher,
            IsExam = true, Status = AssignmentStatuses.Published, DurationMinutes = 30, TotalScore = 10, Questions = [question] };
        db.Assignments.Add(assignment);
        await db.SaveChangesAsync();
        var attemptId = start ? (await Service(db, student.UserId).StartAttemptAsync(assignment.AssignmentId)).AttemptId : Guid.Empty;
        return new(student.UserId, student.StudentId, assignment.AssignmentId, attemptId, question.QuestionId, option.OptionId);
    }

    private AssignmentService Service(ApplicationDbContext db, Guid userId, IGradingService? grading = null)
        => AssignmentServiceFactory.Create(MockCurrentUser.CreateAuthenticated(userId).Object,
            new UserRepository(db), new AssignmentRepository(db), unitOfWork: db, gradingService: grading);

    [PostgresFact]
    public async Task ReviewVisibility_ReleasesAnswersOnlyAfterTeacherPublishesGrades()
    {
        var scenario = await Seed();
        await using var db = fixture.Context();
        var assignment = await db.Assignments.SingleAsync(a => a.AssignmentId == scenario.AssignmentId);
        var roleId = await db.Users.Where(u => u.UserId == scenario.UserId).Select(u => u.RoleId).SingleAsync();
        var other = new StudentProfile { User = new User { RoleId = roleId, FullName = "Review student", Email = $"{Guid.NewGuid()}@test.invalid", Status = "Active", Provider = "Local" } };
        db.ClassStudents.Add(new ClassStudent { ClassId = assignment.ClassId, Student = other, Status = ClassStudentStatus.Active.ToString(), JoinedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        var service = Service(db, scenario.UserId);
        await service.SaveAnswerAsync(scenario.AttemptId, scenario.QuestionId, new SaveStudentAnswerInput(scenario.OptionId));
        var first = await service.SubmitAttemptAsync(scenario.AttemptId);
        first.AllStudentsCompleted.Should().BeFalse();
        first.Questions.Should().BeEmpty();
        first.Score.Should().BeNull();
        db.AssignmentAttempts.Add(new AssignmentAttempt { AssignmentId = assignment.AssignmentId, StudentId = other.StudentId,
            Status = AttemptStatuses.Submitted, StartedAt = DateTime.UtcNow.AddMinutes(-1), SubmittedAt = DateTime.UtcNow, ExpiresAt = DateTime.UtcNow.AddMinutes(20) });
        await db.SaveChangesAsync();
        var hidden = await service.GetAttemptResultAsync(scenario.AttemptId);
        hidden.AllStudentsCompleted.Should().BeTrue();
        hidden.Questions.Should().BeEmpty();
        hidden.Score.Should().BeNull();
        (await db.AssignmentAttempts.SingleAsync(a => a.AttemptId == scenario.AttemptId)).GradesPublishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var review = await service.GetAttemptResultAsync(scenario.AttemptId);
        review.AllStudentsCompleted.Should().BeTrue();
        review.Questions.Should().ContainSingle();
        review.Score.Should().Be(10);
        review.Questions![0].CorrectOptionIds.Should().Contain(scenario.OptionId);
    }

    // Regression: syncing an import review into an already linked draft returned 409 ConcurrentUpdate as soon as a
    // teacher added an answer option (observed against the running API). New options are now registered as explicit INSERTs.
    [PostgresFact]
    public async Task NewOptionOfTrackedQuestion_AddedThroughRepository_IsInserted()
    {
        var scenario = await Seed(start: false);
        await using var db = fixture.Context();
        var question = await db.AssignmentQuestions.Include(q => q.Options).SingleAsync(q => q.QuestionId == scenario.QuestionId);
        var newId = Guid.NewGuid();

        new AssignmentRepository(db).AddQuestionOption(new AssignmentQuestionOption
        { OptionId = newId, QuestionId = question.QuestionId, Content = "Added", IsCorrect = false, OrderIndex = 2 });
        await db.SaveChangesAsync();

        await using var verify = fixture.Context();
        (await verify.AssignmentQuestionOptions.CountAsync(o => o.QuestionId == scenario.QuestionId && !o.IsDeleted)).Should().Be(2);
        (await verify.AssignmentQuestionOptions.AnyAsync(o => o.OptionId == newId)).Should().BeTrue();
    }

    private static ReportViolationInput Report(string type = ExamViolationTypes.TabSwitch, Guid? incident = null, Guid? key = null)
        => new(type, incident ?? Guid.NewGuid(), key ?? Guid.NewGuid());

    private async Task<ViolationResultDto> Send(Scenario scenario, ReportViolationInput? input = null)
    {
        await using var db = fixture.Context();
        return await Service(db, scenario.UserId).ReportViolationAsync(scenario.AttemptId, input ?? Report());
    }

    [PostgresFact]
    public async Task ClipboardProtection_DoesNotRecordOrCountEvents()
    {
        var scenario = await Seed();
        foreach (var type in new[] { ExamViolationTypes.CopyAttempt, ExamViolationTypes.PasteAttempt })
        {
            var result = await Send(scenario, Report(type));
            result.Action.Should().Be("IGNORED");
            result.ViolationCount.Should().Be(0);
            result.Counted.Should().BeFalse();
        }
        await using var db = fixture.Context();
        (await db.Set<ExamViolation>().CountAsync(v => v.AttemptId == scenario.AttemptId)).Should().Be(0);
    }

    [PostgresFact]
    public async Task RepeatedIncidents_CountWithoutLimit_AndResumeKeepsSameAttempt()
    {
        var s = await Seed();
        var first = await Send(s, Report(ExamViolationTypes.CutAttempt));
        first.ViolationCount.Should().Be(1);
        first.Action.Should().Be("WARNING");
        first.Counted.Should().BeTrue();
        first.Limit.Should().BeNull();
        var second = await Send(s);
        second.ViolationCount.Should().Be(2);
        second.SessionStatus.Should().Be("ACTIVE");
        for (var i = 3; i <= 10; i++) (await Send(s)).ViolationCount.Should().Be(i);
        await using var db = fixture.Context();
        var attempt = await db.AssignmentAttempts.SingleAsync(x => x.AttemptId == s.AttemptId);
        attempt.Status.Should().Be(AttemptStatuses.InProgress);
        attempt.SubmittedAt.Should().BeNull();
        attempt.Score.Should().BeNull();
        (await db.Set<ExamViolation>().CountAsync(v => v.AttemptId == s.AttemptId && v.IsCounted)).Should().Be(10);
        (await Service(db, s.UserId).StartAttemptAsync(s.AssignmentId)).AttemptId.Should().Be(s.AttemptId);
        (await db.AssignmentAttempts.CountAsync(a => a.AssignmentId == s.AssignmentId)).Should().Be(1);
    }

    [PostgresFact]
    public async Task SameIncidentThreeEvents_CountOnce_AndRetryReplaysFrozenResponseAfterSubmission()
    {
        var s = await Seed();
        var incident = Guid.NewGuid();
        var request = Report(ExamViolationTypes.TabSwitch, incident);
        await Send(s, Report(ExamViolationTypes.WindowBlur, incident));
        var original = await Send(s, request);
        await Send(s, Report(ExamViolationTypes.FullscreenExit, incident));
        var terminal = await Send(s);
        terminal.ViolationCount.Should().Be(2);
        await using (var submitDb = fixture.Context())
            await Service(submitDb, s.UserId).SubmitAttemptAsync(s.AttemptId);
        (await Send(s, request)).Should().Be(original);
        await using var db = fixture.Context();
        (await db.Set<ExamViolation>().CountAsync(v => v.AttemptId == s.AttemptId)).Should().Be(4);
        (await db.Set<ExamViolation>().CountAsync(v => v.AttemptId == s.AttemptId && v.IsCounted)).Should().Be(2);
    }

    [PostgresFact]
    public async Task ReusedIncidentOutsideWindow_CountsAgain_ClientClockCannotPreventIt()
    {
        var s = await Seed();
        var incident = Guid.NewGuid();
        await Send(s, Report(incident: incident));
        await using (var db = fixture.Context())
            await db.Set<ExamViolation>().Where(v => v.AttemptId == s.AttemptId)
                .ExecuteUpdateAsync(set => set.SetProperty(v => v.OccurredAt, DateTime.UtcNow.AddSeconds(-3)));
        var second = await Send(s, Report(incident: incident) with { ClientOccurredAt = DateTimeOffset.UtcNow.AddYears(-10) });
        second.ViolationCount.Should().Be(2);
    }

    [PostgresFact]
    public async Task Ownership_IsEnforcedBeforeIdempotencyReplay()
    {
        var s = await Seed();
        var other = await Seed();
        var request = Report();
        await Send(s, request);
        await using var db = fixture.Context();
        var act = () => Service(db, other.UserId).ReportViolationAsync(s.AttemptId, request);
        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [PostgresFact]
    public async Task SubmittedAttempt_LateReportsDoNotCount_AndKeysCannotChangePayload()
    {
        var s = await Seed();
        await using var db = fixture.Context();
        await Service(db, s.UserId).SubmitAttemptAsync(s.AttemptId);
        var request = Report();
        (await Send(s, request)).ViolationCount.Should().Be(0);
        var changed = () => Send(s, request with { Type = ExamViolationTypes.CutAttempt });
        await changed.Should().ThrowAsync<ConflictException>();
        (await Send(s, request)).SubmitReason.Should().Be(AttemptSubmitReasons.StudentSubmit);
    }

    [PostgresFact]
    public async Task ReloadAndResume_PreserveAnswersCountAndDeadline()
    {
        var s = await Seed();
        await using (var db = fixture.Context())
            await Service(db, s.UserId).SaveAnswerAsync(s.AttemptId, s.QuestionId, new(s.OptionId));
        await Send(s);
        await using var fresh = fixture.Context();
        var service = Service(fresh, s.UserId);
        var read = await service.GetAttemptQuestionsAsync(s.AttemptId);
        var resumed = await service.StartAttemptAsync(s.AssignmentId);
        read.ViolationCount.Should().Be(1);
        read.SessionStatus.Should().Be("ACTIVE");
        read.SavedAnswers.Should().ContainSingle().Which.SelectedOptionId.Should().Be(s.OptionId);
        resumed.AttemptId.Should().Be(s.AttemptId);
        resumed.StartedAt.Should().Be(read.StartedAt);
        resumed.ExpiresAt.Should().Be(read.ExpiresAt);
        resumed.ViolationCount.Should().Be(1);
    }

    [PostgresFact]
    public async Task ExpiredViolation_UsesTimeoutReason_AndEssayWaitsForGrading()
    {
        var expired = await Seed();
        await using (var db = fixture.Context())
            await db.AssignmentAttempts.Where(a => a.AttemptId == expired.AttemptId)
                .ExecuteUpdateAsync(set => set.SetProperty(a => a.ExpiresAt, DateTime.UtcNow.AddSeconds(-1)));
        var result = await Send(expired);
        result.ViolationCount.Should().Be(0);
        result.SubmitReason.Should().Be(AttemptSubmitReasons.TimeExpired);
        var essay = await Seed(essay: true);
        await Send(essay);
        await Send(essay);
        await using var check = fixture.Context();
        (await check.AssignmentAttempts.SingleAsync(a => a.AttemptId == essay.AttemptId)).Status.Should().Be(AttemptStatuses.InProgress);
        await Service(check, essay.UserId).SubmitAttemptAsync(essay.AttemptId);
        var attempt = await check.AssignmentAttempts.SingleAsync(a => a.AttemptId == essay.AttemptId);
        attempt.Status.Should().Be(AttemptStatuses.Submitted);
        attempt.Score.Should().BeNull();
        attempt.SubmitReason.Should().Be(AttemptSubmitReasons.StudentSubmit);
    }

    private sealed class CountingGrader : IGradingService
    {
        public int Calls;
        public void GradeMcqAnswers(AssignmentAttempt attempt)
        {
            Interlocked.Increment(ref Calls);
            new GradingService().GradeMcqAnswers(attempt);
        }

        public void GradeTrueFalseAnswers(AssignmentAttempt attempt) =>
            new GradingService().GradeTrueFalseAnswers(attempt);

        public GradingResult SummarizeAttempt(AssignmentAttempt attempt) =>
            new GradingService().SummarizeAttempt(attempt);

        public GradingResult GradeAttempt(AssignmentAttempt attempt)
        {
            Interlocked.Increment(ref Calls);
            return new GradingService().GradeAttempt(attempt);
        }
    }

    private sealed class LockGate : DbCommandInterceptor
    {
        public readonly TaskCompletionSource Acquired = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            int result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FOR UPDATE") || command.CommandText.Contains("pg_advisory_xact_lock"))
            {
                Acquired.TrySetResult();
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            }
            return result;
        }
    }

    private async Task AssertDatabaseWaiter()
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        for (var i = 0; i < 100; i++)
        {
            await using var command = new NpgsqlCommand("SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND cardinality(pg_blocking_pids(pid)) > 0", connection);
            if (Convert.ToInt64(await command.ExecuteScalarAsync()) > 0) return;
            await Task.Delay(25);
        }
        throw new Xunit.Sdk.XunitException("The competing request did not block on a PostgreSQL lock.");
    }

    private async Task Race(Func<AssignmentService, Task> first, Func<AssignmentService, Task> second, Guid userId, IGradingService? grader = null)
    {
        var gate = new LockGate();
        await using var firstDb = fixture.Context(gate);
        await using var secondDb = fixture.Context();
        var a = first(Service(firstDb, userId, grader));
        await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
        var b = second(Service(secondDb, userId, grader));
        try { await AssertDatabaseWaiter(); }
        finally { gate.Release.TrySetResult(); }
        await Task.WhenAll(a, b).WaitAsync(TimeSpan.FromSeconds(15));
    }

    [PostgresFact]
    public async Task ViolationWins_ManualSubmitWaits_GradesExactlyOnce()
    {
        var s = await Seed();
        await Send(s);
        var grader = new CountingGrader();
        await Race(service => service.ReportViolationAsync(s.AttemptId, Report()),
            service => service.SubmitAttemptAsync(s.AttemptId), s.UserId, grader);
        grader.Calls.Should().Be(1);
        await using var db = fixture.Context();
        var attempt = await db.AssignmentAttempts.SingleAsync(a => a.AttemptId == s.AttemptId);
        attempt.SubmitReason.Should().Be(AttemptSubmitReasons.StudentSubmit);
        attempt.ViolationCount.Should().Be(2);
    }

    [PostgresFact]
    public async Task ManualSubmitWins_ViolationCannotOverwriteReason_GradesExactlyOnce()
    {
        var s = await Seed();
        await Send(s);
        var grader = new CountingGrader();
        await Race(service => service.SubmitAttemptAsync(s.AttemptId),
            service => service.ReportViolationAsync(s.AttemptId, Report()), s.UserId, grader);
        grader.Calls.Should().Be(1);
        await using var db = fixture.Context();
        var attempt = await db.AssignmentAttempts.SingleAsync(a => a.AttemptId == s.AttemptId);
        attempt.SubmitReason.Should().Be(AttemptSubmitReasons.StudentSubmit);
        attempt.ViolationCount.Should().Be(1);
    }

    [PostgresFact]
    public async Task AutosaveWins_ViolationPreservesCommittedAnswer()
    {
        var s = await Seed();
        await Send(s);
        await Race(service => service.SaveAnswerAsync(s.AttemptId, s.QuestionId, new(s.OptionId)),
            service => service.ReportViolationAsync(s.AttemptId, Report()), s.UserId);
        await using var db = fixture.Context();
        (await db.AssignmentAttempts.SingleAsync(a => a.AttemptId == s.AttemptId)).Score.Should().BeNull();
        (await db.StudentAnswers.SingleAsync(a => a.AttemptId == s.AttemptId)).SelectedOptionId.Should().Be(s.OptionId);
    }

    [PostgresFact]
    public async Task ManualSubmitWins_LaterAutosaveIsRejected()
    {
        var s = await Seed();
        await Send(s);
        await Race(service => service.SubmitAttemptAsync(s.AttemptId), async service =>
        {
            var save = () => service.SaveAnswerAsync(s.AttemptId, s.QuestionId, new(s.OptionId));
            await save.Should().ThrowAsync<BadRequestException>();
        }, s.UserId);
        await using var db = fixture.Context();
        var submittedAnswer = await db.StudentAnswers.SingleAsync(a => a.AttemptId == s.AttemptId);
        submittedAnswer.SelectedOptionId.Should().BeNull();
    }

    [PostgresFact]
    public async Task ConcurrentSameKey_RecordsOnce()
    {
        var s = await Seed();
        var request = Report();
        await Race(service => service.ReportViolationAsync(s.AttemptId, request),
            service => service.ReportViolationAsync(s.AttemptId, request), s.UserId);
        await using var db = fixture.Context();
        (await db.Set<ExamViolation>().CountAsync(v => v.AttemptId == s.AttemptId)).Should().Be(1);
        (await db.AssignmentAttempts.SingleAsync(a => a.AttemptId == s.AttemptId)).ViolationCount.Should().Be(1);
    }

    [PostgresFact]
    public async Task ConcurrentSameIncidentDifferentKeys_CountOnce()
    {
        var s = await Seed();
        var incident = Guid.NewGuid();
        await Race(service => service.ReportViolationAsync(s.AttemptId, Report(ExamViolationTypes.WindowBlur, incident)),
            service => service.ReportViolationAsync(s.AttemptId, Report(ExamViolationTypes.TabSwitch, incident)), s.UserId);
        (await Send(s, Report(ExamViolationTypes.FullscreenExit, incident))).ViolationCount.Should().Be(1);
        await using var db = fixture.Context();
        (await db.Set<ExamViolation>().CountAsync(v => v.AttemptId == s.AttemptId)).Should().Be(3);
        (await db.Set<ExamViolation>().CountAsync(v => v.AttemptId == s.AttemptId && v.IsCounted)).Should().Be(1);
    }

    [PostgresFact]
    public async Task ClientTimestampPrecision_ReplaysAndKeysAreScopedToAttempt()
    {
        var a = await Seed();
        var b = await Seed();
        var request = Report() with { ClientOccurredAt = DateTimeOffset.UtcNow.AddTicks(1) };
        var original = await Send(a, request);
        (await Send(a, request)).Should().Be(original);
        (await Send(b, request)).ViolationCount.Should().Be(1);
    }

    [PostgresFact]
    public async Task InvalidIdsAndTypes_AreRejectedWithoutCreatingHistory()
    {
        var s = await Seed();
        foreach (var request in new[] { Report(key: Guid.Empty), Report(incident: Guid.Empty), Report("UNKNOWN") })
        {
            var act = () => Send(s, request);
            await act.Should().ThrowAsync<ValidationException>();
        }
        await using var db = fixture.Context();
        (await db.Set<ExamViolation>().CountAsync(v => v.AttemptId == s.AttemptId)).Should().Be(0);
    }

    [PostgresFact]
    public async Task TeacherIdentity_CannotReportViolation()
    {
        var s = await Seed();
        await using var db = fixture.Context();
        var teacherUserId = await db.Assignments.Where(a => a.AssignmentId == s.AssignmentId)
            .Select(a => a.CreatedByTeacher.UserId).SingleAsync();
        var act = () => Service(db, teacherUserId).ReportViolationAsync(s.AttemptId, Report());
        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [PostgresFact]
    public async Task ExpiredAutosave_CommitsTimeoutButRejectsTheAnswer()
    {
        var s = await Seed();
        await using var db = fixture.Context();
        await db.AssignmentAttempts.Where(a => a.AttemptId == s.AttemptId)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.ExpiresAt, DateTime.UtcNow.AddSeconds(-1)));
        var save = () => Service(db, s.UserId).SaveAnswerAsync(s.AttemptId, s.QuestionId, new(s.OptionId));
        await save.Should().ThrowAsync<BadRequestException>();
        await using var check = fixture.Context();
        var attempt = await check.AssignmentAttempts.SingleAsync(a => a.AttemptId == s.AttemptId);
        attempt.Status.Should().Be(AttemptStatuses.Expired);
        attempt.SubmitReason.Should().Be(AttemptSubmitReasons.TimeExpired);
        var timeoutAnswer = await check.StudentAnswers.SingleAsync(a => a.AttemptId == s.AttemptId);
        timeoutAnswer.SelectedOptionId.Should().BeNull();
    }

    [PostgresFact]
    public async Task ConcurrentDifferentIncidents_CountBothWithoutGrading()
    {
        var s = await Seed();
        var grader = new CountingGrader();
        await Race(service => service.ReportViolationAsync(s.AttemptId, Report()),
            service => service.ReportViolationAsync(s.AttemptId, Report()), s.UserId, grader);
        grader.Calls.Should().Be(0);
        await using var db = fixture.Context();
        (await db.AssignmentAttempts.SingleAsync(a => a.AttemptId == s.AttemptId)).ViolationCount.Should().Be(2);
    }

    [PostgresFact]
    public async Task ConcurrentStart_CreatesOnlyOneActiveAttempt()
    {
        var s = await Seed(start: false);
        await Race(service => service.StartAttemptAsync(s.AssignmentId),
            service => service.StartAttemptAsync(s.AssignmentId), s.UserId);
        await using var db = fixture.Context();
        (await db.AssignmentAttempts.CountAsync(a => a.AssignmentId == s.AssignmentId)).Should().Be(1);
    }

    private sealed class FailAfterSave : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Injected failure after SQL writes, before commit");
    }

    [PostgresFact]
    public async Task FailureAfterSqlWrites_RollsBackCountHistoryGradingAndFinalState()
    {
        var s = await Seed();
        await Send(s);
        await using (var failing = fixture.Context(new FailAfterSave()))
        {
            var act = () => Service(failing, s.UserId).ReportViolationAsync(s.AttemptId, Report());
            await act.Should().ThrowAsync<InvalidOperationException>();
        }
        await using var db = fixture.Context();
        var attempt = await db.AssignmentAttempts.SingleAsync(a => a.AttemptId == s.AttemptId);
        attempt.ViolationCount.Should().Be(1);
        attempt.Status.Should().Be(AttemptStatuses.InProgress);
        attempt.SubmittedAt.Should().BeNull();
        attempt.SubmitReason.Should().BeNull();
        attempt.Score.Should().BeNull();
        (await db.Set<ExamViolation>().CountAsync(v => v.AttemptId == s.AttemptId)).Should().Be(1);
        (await Send(s)).Action.Should().Be("WARNING");
    }

    [PostgresFact]
    public async Task TeacherReport_CountsRepresentativeTypes_AndProtectsOwnership()
    {
        var s = await Seed();
        var incident = Guid.NewGuid();
        var first = await Send(s, Report(ExamViolationTypes.WindowBlur, incident));
        var second = await Send(s, Report(ExamViolationTypes.TabSwitch, incident));
        second.Counted.Should().BeFalse();
        second.CountedViolationId.Should().Be(first.CountedViolationId);
        await Send(s, Report(ExamViolationTypes.FullscreenExit, incident));
        await Send(s, Report(ExamViolationTypes.TabSwitch));
        await Send(s, Report(ExamViolationTypes.FullscreenExit));
        await using var db = fixture.Context();
        var teacherId = await db.Assignments.Where(a => a.AssignmentId == s.AssignmentId)
            .Select(a => a.Class.Teacher.UserId).SingleAsync();
        var service = Service(db, teacherId);
        var report = await service.GetAntiCheatReportAsync(s.AssignmentId);
        var row = report.Items.Should().ContainSingle().Subject;
        row.ViolationCount.Should().Be(3);
        row.CountsByType.Should().Contain(new ViolationTypeCountDto(ExamViolationTypes.TabSwitch, 2));
        row.CountsByType.Should().Contain(new ViolationTypeCountDto(ExamViolationTypes.FullscreenExit, 1));
        row.CountsByType.Sum(x => x.Count).Should().Be(row.ViolationCount);
        var history = await service.GetAttemptViolationsAsync(s.AssignmentId, s.AttemptId, 1, 2);
        history.TotalCount.Should().Be(3);
        history.Items.Should().HaveCount(2);
        var lastPage = await service.GetAttemptViolationsAsync(s.AssignmentId, s.AttemptId, 2, 2);
        lastPage.Items.Single().Events.Should().HaveCount(3);
        lastPage.Items.Single().Type.Should().Be(ExamViolationTypes.TabSwitch);
        var other = await Seed();
        var forbidden = () => service.GetAntiCheatReportAsync(other.AssignmentId);
        await forbidden.Should().ThrowAsync<ForbiddenException>();
        var wrongParent = () => service.GetAttemptViolationsAsync(s.AssignmentId, other.AttemptId);
        await wrongParent.Should().ThrowAsync<NotFoundException>();
        var studentReport = () => Service(db, s.UserId).GetAntiCheatReportAsync(s.AssignmentId);
        await studentReport.Should().ThrowAsync<ForbiddenException>();
        var invalidPage = () => service.GetAntiCheatReportAsync(s.AssignmentId, 0);
        await invalidPage.Should().ThrowAsync<BadRequestException>();
    }

    [PostgresFact]
    public async Task ViolationWins_AutosaveStillAllowed_AndNoGrading()
    {
        var s = await Seed();
        var grader = new CountingGrader();
        await Race(service => service.ReportViolationAsync(s.AttemptId, Report()),
            service => service.SaveAnswerAsync(s.AttemptId, s.QuestionId, new(s.OptionId)), s.UserId, grader);
        grader.Calls.Should().Be(0);
        await using var db = fixture.Context();
        (await db.StudentAnswers.SingleAsync(a => a.AttemptId == s.AttemptId)).SelectedOptionId.Should().Be(s.OptionId);
        (await db.AssignmentAttempts.SingleAsync(a => a.AttemptId == s.AttemptId)).Status.Should().Be(AttemptStatuses.InProgress);
    }

    [PostgresFact]
    public async Task RepresentativeType_IsOrderIndependent_AndDuplicateDoesNotExtendWindow()
    {
        foreach (var types in new[] {
            new[] { ExamViolationTypes.TabSwitch, ExamViolationTypes.FullscreenExit, ExamViolationTypes.WindowBlur },
            new[] { ExamViolationTypes.FullscreenExit, ExamViolationTypes.WindowBlur, ExamViolationTypes.TabSwitch },
            new[] { ExamViolationTypes.WindowBlur, ExamViolationTypes.TabSwitch, ExamViolationTypes.FullscreenExit } })
        {
            var s = await Seed();
            var incident = Guid.NewGuid();
            foreach (var type in types) await Send(s, Report(type, incident));
            await using var db = fixture.Context();
            var root = await db.Set<ExamViolation>().SingleAsync(v => v.AttemptId == s.AttemptId && v.IsCounted);
            root.RepresentativeType.Should().Be(ExamViolationTypes.TabSwitch);
            // Keep duplicates recent but age only the original fixed-window anchor.
            root.OccurredAt = DateTime.UtcNow.AddSeconds(-3);
            await db.SaveChangesAsync();
            (await Send(s, Report(ExamViolationTypes.TabSwitch, incident))).ViolationCount.Should().Be(2);
        }
    }

    [PostgresFact]
    public async Task RepresentativeUpdateAndRawEvent_RollBackTogether()
    {
        var s = await Seed();
        var incident = Guid.NewGuid();
        await Send(s, Report(ExamViolationTypes.WindowBlur, incident));
        await using (var failing = fixture.Context(new FailAfterSave()))
        {
            var act = () => Service(failing, s.UserId).ReportViolationAsync(s.AttemptId, Report(ExamViolationTypes.TabSwitch, incident));
            await act.Should().ThrowAsync<InvalidOperationException>();
        }
        await using var db = fixture.Context();
        var events = await db.Set<ExamViolation>().Where(v => v.AttemptId == s.AttemptId).ToListAsync();
        events.Should().ContainSingle().Which.RepresentativeType.Should().Be(ExamViolationTypes.WindowBlur);
        (await db.AssignmentAttempts.SingleAsync(a => a.AttemptId == s.AttemptId)).ViolationCount.Should().Be(1);
    }
}
