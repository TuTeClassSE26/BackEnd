using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Analytics;
using TuteClass.Application.Services.Analytics.Models;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.LearningPaths;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Curriculum;
using TuteClass.Domain.Entities.LearningPaths;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.LearningPaths;

/// <summary>
/// End-to-end over the real service + repository + ApplicationDbContext (EF InMemory). Every service call gets a fresh
/// DbContext on the same database, like one HTTP request each, so missing Includes / tracking bugs show up.
/// </summary>
public sealed class LearningPathServiceFlowTests
{
    private static readonly DateOnly Monday = new(2026, 11, 16);

    private readonly InMemoryDatabaseRoot _root = new();
    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly Guid _subjectId = Guid.NewGuid();
    private readonly Guid _seriesId = Guid.NewGuid();
    private readonly Guid _classId = Guid.NewGuid();
    private readonly Guid _teacherId = Guid.NewGuid();
    private readonly Guid _teacherUserId = Guid.NewGuid();
    private readonly Guid _studentId = Guid.NewGuid();
    private readonly Guid _studentUserId = Guid.NewGuid();
    private readonly Guid _otherTeacherUserId = Guid.NewGuid();
    private readonly Guid _otherStudentUserId = Guid.NewGuid();
    private readonly List<CurriculumNode> _nodes = [];
    private readonly List<NotificationOutboxEnqueueCommand> _notifications = [];
    private readonly Mock<ILearningPathAiClient> _ai = new();
    private Guid _actingUserId;
    private IReadOnlyList<AssessmentAssignmentInput> _history = [];

    private readonly CurriculumNode _chapter;
    private readonly CurriculumNode _lessonA;
    private readonly CurriculumNode _lessonB;
    private readonly List<CurriculumNode> _knowledgeA = [];
    private readonly List<CurriculumNode> _knowledgeB = [];

    public LearningPathServiceFlowTests()
    {
        _chapter = Node(CurriculumNodeType.Chapter, "Chương 2. Phương trình", null, 1);
        _lessonA = Node(CurriculumNodeType.Lesson, "Bài A: Phương trình bậc hai", _chapter.CurriculumNodeId, 1);
        _lessonB = Node(CurriculumNodeType.Lesson, "Bài B: Định lí Vi-ét", _chapter.CurriculumNodeId, 2);
        for (var i = 1; i <= 3; i++)
            _knowledgeA.Add(Node(CurriculumNodeType.Knowledge, $"A-KT{i}", _lessonA.CurriculumNodeId, i, $"Yêu cầu A{i}"));
        for (var i = 1; i <= 2; i++)
            _knowledgeB.Add(Node(CurriculumNodeType.Knowledge, $"B-KT{i}", _lessonB.CurriculumNodeId, i, $"Yêu cầu B{i}"));
        SeedBank();
    }

    // ── Fixture ─────────────────────────────────────────────────────────────

    private CurriculumNode Node(CurriculumNodeType type, string name, Guid? parent, int order, string? requirement = null)
    {
        var node = new CurriculumNode
        {
            CurriculumNodeId = Guid.NewGuid(), SubjectId = _subjectId, TextbookSeriesId = _seriesId, GradeLevel = "Grade10",
            ParentId = parent, NodeType = type, Name = name, Requirement = requirement, SortOrder = order, Code = name
        };
        _nodes.Add(node);
        return node;
    }

    // One InMemoryDatabaseRoot per test means one EF internal service provider per test; past 20 in a process EF turns
    // that warning into an error, so it is ignored here (expected for isolated in-memory databases).
    // The production AuditableEntityInterceptor runs too: it resets IsDeleted on added rows, which bites code that adds
    // and soft-deletes in the same request.
    private ApplicationDbContext Db()
    {
        var user = new Mock<ICurrentUser>();
        user.SetupGet(x => x.UserId).Returns(() => _actingUserId);
        var clock = new Mock<IDateTime>();
        clock.SetupGet(x => x.UtcNow).Returns(() => DateTime.UtcNow);
        return new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(_dbName, _root)
            .AddInterceptors(new TuteClass.Infrastructure.Persistence.Interceptors.AuditableEntityInterceptor(user.Object, clock.Object))
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.ManyServiceProvidersCreatedWarning))
            .Options);
    }

    /// <summary>8 confirmed MCQs per (knowledge × level) in a published assignment of the teacher.</summary>
    private void SeedBank()
    {
        using var db = Db();
        var assignment = new Assignment
        {
            ClassId = _classId, CreatedByTeacherId = _teacherId, Title = "Đề cũ", Status = AssignmentStatuses.Published
        };
        foreach (var k in _knowledgeA.Concat(_knowledgeB))
        foreach (var level in new[] { CognitiveLevel.Recognize, CognitiveLevel.Understand, CognitiveLevel.Apply })
        for (var i = 0; i < 8; i++)
        {
            var q = new AssignmentQuestion
            {
                AssignmentId = assignment.AssignmentId, QuestionType = "MCQ", Content = $"{k.Name} {level} #{i}", Score = 1,
                CurriculumNodeId = k.CurriculumNodeId, CognitiveLevel = level, TagConfirmed = true
            };
            q.Options.Add(new AssignmentQuestionOption { QuestionId = q.QuestionId, Content = "Đúng", IsCorrect = true, OrderIndex = 1 });
            q.Options.Add(new AssignmentQuestionOption { QuestionId = q.QuestionId, Content = "Sai", IsCorrect = false, OrderIndex = 2 });
            assignment.Questions.Add(q);
        }

        // Unconfirmed tags and drafts must never be picked.
        var draft = new Assignment { ClassId = _classId, CreatedByTeacherId = _teacherId, Title = "Nháp", Status = AssignmentStatuses.Draft };
        draft.Questions.Add(new AssignmentQuestion
        {
            AssignmentId = draft.AssignmentId, QuestionType = "MCQ", Content = "NHÁP", CurriculumNodeId = _knowledgeA[0].CurriculumNodeId,
            CognitiveLevel = CognitiveLevel.Recognize, TagConfirmed = true,
            Options = [new AssignmentQuestionOption { Content = "x", IsCorrect = true }, new AssignmentQuestionOption { Content = "y" }]
        });
        db.AddRange(assignment, draft);
        db.SaveChanges();
    }

    /// <summary>Weak on lesson A (Nhận biết 1/5), strong on lesson B (Vận dụng 5/5) → A = REMEDIATE, B = EXTEND.</summary>
    private void UseMixedHistory()
    {
        var assignmentId = Guid.NewGuid();
        var questions = new List<AssessmentQuestionInput>();
        for (var i = 0; i < 5; i++)
            questions.Add(HistoryQuestion(assignmentId, _knowledgeA[i % 3], _lessonA, CognitiveLevel.Recognize, i == 0 ? 1m : 0m));
        for (var i = 0; i < 5; i++)
            questions.Add(HistoryQuestion(assignmentId, _knowledgeB[i % 2], _lessonB, CognitiveLevel.Apply, 1m));
        _history =
        [
            new AssessmentAssignmentInput(assignmentId, "KT 15'", new DateTime(2026, 11, 1), 15,
                new DateTime(2026, 11, 1, 1, 0, 0), new DateTime(2026, 11, 1, 1, 10, 0), questions)
        ];
    }

    private AssessmentQuestionInput HistoryQuestion(
        Guid assignmentId, CurriculumNode knowledge, CurriculumNode lesson, CognitiveLevel level, decimal earned) =>
        new(Guid.NewGuid(), assignmentId, 1m, earned, true, true, knowledge.CurriculumNodeId, knowledge.Name,
            lesson.CurriculumNodeId, lesson.Name, _chapter.CurriculumNodeId, _chapter.Name, level, null, null, false, false);

    private (LearningPathService Service, ApplicationDbContext Db) Service()
    {
        var db = Db();
        var currentUser = new Mock<ICurrentUser>();
        currentUser.SetupGet(x => x.IsAuthenticated).Returns(true);
        currentUser.SetupGet(x => x.UserId).Returns(() => _actingUserId);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, bool _, CancellationToken _) => UserOf(id));

        var classes = new Mock<IClassRepository>();
        classes.Setup(x => x.GetByIdWithDetailsAsync(_classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new ClassEntity
            {
                ClassId = _classId, TeacherId = _teacherId, SubjectId = _subjectId, GradeLevel = "Grade10",
                Subject = new Subject { SubjectId = _subjectId, SubjectName = "Toán" },
                Teacher = new TeacherProfile { TeacherId = _teacherId, UserId = _teacherUserId }
            });
        classes.Setup(x => x.GetEnrollmentAsync(_classId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new ClassStudent
            {
                ClassId = _classId, StudentId = _studentId, Status = ClassStudentStatus.Active.ToString(),
                Student = new StudentProfile { StudentId = _studentId, UserId = _studentUserId }
            });

        var curriculum = new Mock<ICurriculumRepository>();
        curriculum.Setup(x => x.ListByIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, CancellationToken _) => _nodes.Where(n => ids.Contains(n.CurriculumNodeId)).ToList());
        curriculum.Setup(x => x.ListNodesAsync(_subjectId, "Grade10", _seriesId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _nodes);

        var assessment = new Mock<IStudentAssessmentService>();
        assessment.Setup(x => x.GetLearningSignalsAsync(_classId, _studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new LearningSignalSnapshot(
                StudentAssessmentCalculator.Compute("Toán", _history), _history.SelectMany(a => a.Questions).ToList()));

        var notifications = new Mock<INotificationOutboxWriter>();
        notifications.Setup(x => x.EnqueueAsync(It.IsAny<NotificationOutboxEnqueueCommand>(), It.IsAny<CancellationToken>()))
            .Callback((NotificationOutboxEnqueueCommand c, CancellationToken _) => _notifications.Add(c))
            .Returns(Task.CompletedTask);

        var service = new LearningPathService(
            new LearningPathRepository(db), classes.Object, users.Object, curriculum.Object, assessment.Object, db,
            currentUser.Object, notifications.Object, _ai.Object, NullLogger<LearningPathService>.Instance);
        return (service, db);
    }

    private User? UserOf(Guid id)
    {
        if (id == _teacherUserId)
            return new User { UserId = id, TeacherProfile = new TeacherProfile { TeacherId = _teacherId, UserId = id } };
        if (id == _otherTeacherUserId)
            return new User { UserId = id, TeacherProfile = new TeacherProfile { TeacherId = Guid.NewGuid(), UserId = id } };
        if (id == _studentUserId)
            return new User { UserId = id, StudentProfile = new StudentProfile { StudentId = _studentId, UserId = id } };
        if (id == _otherStudentUserId)
            return new User { UserId = id, StudentProfile = new StudentProfile { StudentId = Guid.NewGuid(), UserId = id } };
        return null;
    }

    private async Task<T> AsTeacher<T>(Func<LearningPathService, Task<T>> call)
    {
        _actingUserId = _teacherUserId;
        var (service, db) = Service();
        await using (db)
            return await call(service);
    }

    private async Task<T> AsStudent<T>(Func<LearningPathService, Task<T>> call)
    {
        _actingUserId = _studentUserId;
        var (service, db) = Service();
        await using (db)
            return await call(service);
    }

    private CreateLearningPathInput Input(bool preTest = true, int weeks = 2) =>
        new(null, null, [_chapter.CurriculumNodeId], null, Monday, weeks, [1, 3, 5], 45, preTest);

    /// <summary>Reads the stored activity (with answers) straight from the database.</summary>
    private LearningPathActivity StoredActivity(Guid activityId)
    {
        using var db = Db();
        return db.LearningPathActivities.AsNoTracking().Single(a => a.ActivityId == activityId);
    }

    private ActivitySubmission Answer(Guid activityId, Func<QuizQuestion, bool> correctWhen)
    {
        var content = LearningContentJson.Deserialize<QuizContent>(StoredActivity(activityId).ContentJson)!;
        return new ActivitySubmission(
            content.Questions.Select(q => new QuizAnswerSubmission(
                q.Id, [q.Options.First(o => o.IsCorrect == correctWhen(q)).Id], null)).ToList(),
            null, null);
    }

    private static LearningActivityDto Next(LearningPathDetailDto detail) =>
        detail.Stages.SelectMany(s => s.Sessions).SelectMany(s => s.Activities)
            .Single(a => a.Status == LearningActivityStatuses.Available);

    private static IReadOnlyList<LearningActivityDto> All(LearningPathDetailDto detail) =>
        detail.Stages.SelectMany(s => s.Sessions).SelectMany(s => s.Activities).OrderBy(a => a.OrderIndex).ToList();

    // ── Tests ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Full_flow_pre_test_replan_test_out_remedial_final_report()
    {
        UseMixedHistory();

        // Suggestion reflects the history.
        var suggestion = await AsTeacher(s => s.GetSuggestionAsync(_classId, _studentId, null));
        suggestion.Lessons.Select(l => (l.Name, l.Strategy)).Should().BeEquivalentTo(new[]
        {
            (_lessonA.Name, StageStrategies.Remediate), (_lessonB.Name, StageStrategies.Extend)
        });

        // Create: chapter expands to both lessons in curriculum order; pre-test first, final last.
        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input()));
        var pathId = created.Summary.LearningPathId;
        created.Summary.HasPreTest.Should().BeTrue();
        created.Summary.Status.Should().Be(LearningPathStatuses.Draft);
        created.Stages.Select(s => s.Strategy).Should().Equal(
            StageStrategies.PreTest, StageStrategies.Remediate, StageStrategies.Extend, StageStrategies.FinalTest);
        created.Stages.Single(s => s.Strategy == StageStrategies.Remediate).Sessions.Count
            .Should().BeGreaterThan(created.Stages.Single(s => s.Strategy == StageStrategies.Extend).Sessions.Count);
        All(created).Select(a => a.OrderIndex).Should().Equal(Enumerable.Range(1, All(created).Count));
        All(created).Should().OnlyContain(a => a.Status == LearningActivityStatuses.Locked);

        // No draft question and no duplicate bank question inside the path (final test excepted).
        var questionIds = All(created)
            .Where(a => a.Kind != LearningActivityKinds.FinalTest && LearningActivityKinds.UsesQuestions(a.Kind))
            .SelectMany(a => LearningContentJson.Deserialize<QuizContent>(StoredActivity(a.ActivityId).ContentJson)!.Questions)
            .ToList();
        questionIds.Should().NotContain(q => q.Content == "NHÁP");
        questionIds.Select(q => q.SourceQuestionId).Should().OnlyHaveUniqueItems();

        // Students do not see drafts.
        await FluentActions.Awaiting(() => AsStudent(s => s.GetMineAsync(pathId))).Should().ThrowAsync<NotFoundException>();

        // Publishing tops up what the bank can still give and never refuses because of missing questions.
        var publishResult = await AsTeacher(s => s.PublishAsync(pathId));
        var published = publishResult.Path;
        published.Summary.Status.Should().Be(LearningPathStatuses.Published);
        publishResult.DroppedActivities.Should().BeEmpty("every activity has content with this bank");
        Next(published).Kind.Should().Be(LearningActivityKinds.PreTest);
        _notifications.Should().ContainSingle(n => n.EventType == NotificationEventTypes.LearningPathPublished
                                                   && n.RecipientUserIds.Contains(_studentUserId));

        // Student view hides answers and locked content.
        var mine = await AsStudent(s => s.GetMineAsync(pathId));
        JsonSerializer.Serialize(Next(mine).Content).Should().NotContain("isCorrect");
        JsonSerializer.Serialize(All(mine).Last().Content).Should().Be("{}");

        // Pre-test: everything on A right, everything on B wrong → A becomes EXTEND, B becomes REMEDIATE.
        var preId = Next(mine).ActivityId;
        var pre = await AsStudent(s => s.SubmitActivityAsync(preId, Answer(preId, q => q.LessonNodeId == _lessonA.CurriculumNodeId)));
        pre.Status.Should().Be(LearningActivityStatuses.Completed);
        pre.RevealedContent.Should().NotBeNull();
        pre.PlanChanges.Should().HaveCount(2);

        var replanned = await AsTeacher(s => s.GetForTeacherAsync(pathId));
        var stageA = replanned.Stages.Single(s => s.CurriculumNodeId == _lessonA.CurriculumNodeId);
        var stageB = replanned.Stages.Single(s => s.CurriculumNodeId == _lessonB.CurriculumNodeId);
        stageA.Strategy.Should().Be(StageStrategies.Extend);
        stageB.Strategy.Should().Be(StageStrategies.Remediate);
        stageA.AdjustedByPreTest.Should().BeTrue();
        stageA.PreTestPercent.Should().Be(100m);
        stageB.PreTestPercent.Should().Be(0m);
        stageA.Sessions.Count.Should().Be(created.Stages.Single(s => s.CurriculumNodeId == _lessonA.CurriculumNodeId).Sessions.Count,
            "the calendar does not move when the strategy changes");
        All(replanned).Select(a => a.OrderIndex).Should().Equal(Enumerable.Range(1, All(replanned).Count));
        stageA.Sessions.SelectMany(s => s.Activities).Should().NotContain(a => a.Kind == LearningActivityKinds.Flashcard);
        stageB.Sessions.SelectMany(s => s.Activities).Should().Contain(a => a.Kind == LearningActivityKinds.Flashcard);

        // Lesson A: pass the test-out checkpoint → the practice of A is skipped, its challenge sets are not.
        var testOut = Next(replanned);
        testOut.CanTestOut.Should().BeTrue();
        stageA.Sessions.SelectMany(s => s.Activities).Should().Contain(a => a.IsChallenge && a.Title.StartsWith("Thử thách"));
        await AsStudent(s => s.SubmitActivityAsync(testOut.ActivityId, Answer(testOut.ActivityId, _ => true)));
        var afterTestOut = await AsTeacher(s => s.GetForTeacherAsync(pathId));
        var restOfA = afterTestOut.Stages.Single(s => s.StageId == stageA.StageId).Sessions.SelectMany(s => s.Activities)
            .Where(a => a.ActivityId != testOut.ActivityId).ToList();
        restOfA.Where(a => !a.IsChallenge).Should().OnlyContain(a => a.Status == LearningActivityStatuses.Skipped);
        restOfA.Where(a => a.IsChallenge).Should().OnlyContain(a => a.Status != LearningActivityStatuses.Skipped);
        // The student goes straight to the challenges of A.
        while (Next(afterTestOut) is { IsChallenge: true } challenge)
        {
            restOfA.Select(a => a.ActivityId).Should().Contain(challenge.ActivityId, "the challenge belongs to lesson A");
            await AsStudent(s => s.SubmitActivityAsync(challenge.ActivityId, Answer(challenge.ActivityId, _ => true)));
            afterTestOut = await AsTeacher(s => s.GetForTeacherAsync(pathId));
        }

        // Lesson B: flashcards seed the review queue.
        var cards = Next(afterTestOut);
        cards.Kind.Should().Be(LearningActivityKinds.Flashcard);
        var deck = LearningContentJson.Deserialize<FlashcardContent>(StoredActivity(cards.ActivityId).ContentJson)!;
        await AsStudent(s => s.SubmitActivityAsync(cards.ActivityId, new ActivitySubmission(null, null, [deck.Cards[0].Id])));
        var queue = await AsStudent(s => s.GetDueFlashcardsAsync(pathId));
        queue.TotalCards.Should().Be(deck.Cards.Count);
        queue.DueCount.Should().Be(0, "first review is tomorrow at the earliest");

        // Work through B until its checkpoint, then fail it on every attempt.
        LearningActivityDto current;
        while ((current = Next(await AsTeacher(s => s.GetForTeacherAsync(pathId)))).Kind != LearningActivityKinds.Checkpoint)
        {
            var submission = current.Kind == LearningActivityKinds.Matching
                ? MatchAll(current.ActivityId)
                : Answer(current.ActivityId, _ => true);
            await AsStudent(s => s.SubmitActivityAsync(current.ActivityId, submission));
        }

        var checkpoint = current;
        SubmitActivityResultDto failed = null!;
        for (var i = 0; i < checkpoint.MaxAttempts; i++)
            failed = await AsStudent(s => s.SubmitActivityAsync(checkpoint.ActivityId, Answer(checkpoint.ActivityId, _ => false)));
        failed.Passed.Should().BeFalse();
        failed.PlanChanges.Should().ContainSingle().Which.Should().Contain("buổi bổ sung");
        _notifications.Should().Contain(n => n.EventType == NotificationEventTypes.LearningPathNeedsSupport
                                             && n.RecipientUserIds.Contains(_teacherUserId));

        // Out of attempts, the checkpoint can still be redone as practice: every try is counted, but it stays failed
        // and no second remedial session is added.
        var extra = await AsStudent(s => s.SubmitActivityAsync(checkpoint.ActivityId, Answer(checkpoint.ActivityId, _ => true)));
        extra.IsPractice.Should().BeTrue();
        extra.ScorePercent.Should().Be(100m);
        extra.AttemptCount.Should().Be(checkpoint.MaxAttempts + 1);
        extra.AttemptsLeft.Should().Be(0);
        extra.PlanChanges.Should().BeEmpty();
        var storedCheckpoint = StoredActivity(checkpoint.ActivityId);
        storedCheckpoint.AttemptCount.Should().Be(checkpoint.MaxAttempts + 1);
        storedCheckpoint.Passed.Should().BeFalse();
        storedCheckpoint.BestScorePercent.Should().Be(0m);
        storedCheckpoint.Status.Should().Be(LearningActivityStatuses.Completed);

        var withRemedial = await AsTeacher(s => s.GetForTeacherAsync(pathId));
        var stageBNow = withRemedial.Stages.Single(s => s.StageId == stageB.StageId);
        stageBNow.RemedialCount.Should().Be(1);
        stageBNow.Sessions.Last().Title.Should().StartWith("Buổi bổ sung");
        Next(withRemedial).SessionIdOf(withRemedial).Should().Be(stageBNow.Sessions.Last().SessionId);
        All(withRemedial).Select(a => a.OrderIndex).Should().Equal(Enumerable.Range(1, All(withRemedial).Count));
        All(withRemedial).Last().Kind.Should().Be(LearningActivityKinds.FinalTest, "remedial goes before the final test");

        // Remedial session and final test, all correct.
        while ((current = Next(await AsTeacher(s => s.GetForTeacherAsync(pathId)))).Kind != LearningActivityKinds.FinalTest)
            await AsStudent(s => s.SubmitActivityAsync(current.ActivityId,
                current.Kind == LearningActivityKinds.Flashcard ? new ActivitySubmission(null, null, []) : Answer(current.ActivityId, _ => true)));
        var final = await AsStudent(s => s.SubmitActivityAsync(current.ActivityId, Answer(current.ActivityId, _ => true)));
        final.PathStatus.Should().Be(LearningPathStatuses.Completed);
        _notifications.Should().Contain(n => n.EventType == NotificationEventTypes.LearningPathCompleted);

        var report = await AsStudent(s => s.GetReportAsync(pathId));
        report.ComparableDifficulty.Should().BeTrue();
        report.FinalTestPercent.Should().Be(100m);
        report.DeltaFromPreTest.Should().BeGreaterThan(0m);
        var reportB = report.Stages.Single(s => s.StageId == stageB.StageId);
        reportB.PreTestPercent.Should().Be(0m);
        reportB.FinalTestPercent.Should().Be(100m);
        reportB.DeltaFromPreTest.Should().Be(100m);
        reportB.RemedialCount.Should().Be(1);

        // A finished path can be redone as practice: graded with answers and counted as one more attempt, but
        // progress, scores and the report do not move.
        var practice = await AsStudent(s => s.SubmitActivityAsync(current.ActivityId, Answer(current.ActivityId, _ => false)));
        practice.IsPractice.Should().BeTrue();
        practice.ScorePercent.Should().Be(0m);
        practice.RevealedContent.Should().NotBeNull();
        practice.PathStatus.Should().Be(LearningPathStatuses.Completed);
        practice.AttemptCount.Should().Be(2);
        var after = await AsStudent(s => s.GetReportAsync(pathId));
        after.FinalTestPercent.Should().Be(100m);
        var storedFinal = StoredActivity(current.ActivityId);
        storedFinal.AttemptCount.Should().Be(2);
        storedFinal.BestScorePercent.Should().Be(100m);
        storedFinal.LastScorePercent.Should().Be(100m);
        storedFinal.Passed.Should().BeTrue();
    }

    private ActivitySubmission MatchAll(Guid activityId)
    {
        var content = LearningContentJson.Deserialize<MatchingContent>(StoredActivity(activityId).ContentJson)!;
        return new ActivitySubmission(null, content.Pairs.Select(p => new MatchSubmission(p.LeftId, p.RightId)).ToList(), null);
    }

    [Fact]
    public async Task Without_pre_test_report_is_not_comparable_and_schedule_errors_are_400()
    {
        UseMixedHistory();
        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input(preTest: false)));
        created.Summary.HasPreTest.Should().BeFalse();
        created.Stages.Should().NotContain(s => s.Strategy == StageStrategies.PreTest);

        var report = await AsTeacher(s => s.GetReportAsync(created.Summary.LearningPathId));
        report.ComparableDifficulty.Should().BeFalse();
        report.Note.Should().Contain("tham khảo");

        await FluentActions.Awaiting(() => AsTeacher(s => s.CreateAsync(_classId, _studentId,
                new CreateLearningPathInput(null, null, [_chapter.CurriculumNodeId], null, Monday, 1, [1], 45))))
            .Should().ThrowAsync<BadRequestException>().WithMessage("*cần ít nhất 3 buổi*");
        await FluentActions.Awaiting(() => AsTeacher(s => s.CreateAsync(_classId, _studentId,
                new CreateLearningPathInput(null, null, [Guid.NewGuid()], null, Monday, 2, [1, 3], 45))))
            .Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Teacher_list_tracks_position_lag_and_names()
    {
        using (var db = Db())
        {
            db.Add(new ClassEntity { ClassId = _classId, TeacherId = _teacherId, SubjectId = _subjectId, ClassName = "10A1", GradeLevel = "Grade10" });
            db.Add(new StudentProfile
            {
                StudentId = _studentId, UserId = _studentUserId,
                User = new User { UserId = _studentUserId, FullName = "Nguyễn Văn Khang", Email = "khang@example.test" }
            });
            db.SaveChanges();
        }

        var draft = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input(preTest: false)));
        var running = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input()));
        await AsTeacher(s => s.PublishAsync(running.Summary.LearningPathId));
        var mine = await AsStudent(s => s.GetMineAsync(running.Summary.LearningPathId));
        var preId = Next(mine).ActivityId;
        await AsStudent(s => s.SubmitActivityAsync(preId, Answer(preId, _ => true)));

        var rows = await AsTeacher(s => s.ListForTeacherAsync(null, null));
        rows.Should().HaveCount(2);
        rows.Should().OnlyContain(r => r.ClassName == "10A1" && r.StudentName == "Nguyễn Văn Khang");

        var row = rows.Single(r => r.Summary.LearningPathId == running.Summary.LearningPathId);
        row.Summary.CompletedActivities.Should().Be(1);
        row.CompletedStages.Should().Be(1, "the pre-test stage is done");
        row.TotalStages.Should().Be(running.Stages.Count);
        var detail = await AsTeacher(s => s.GetForTeacherAsync(running.Summary.LearningPathId));
        row.CurrentActivityId.Should().Be(Next(detail).ActivityId);
        row.CurrentStageTitle.Should().NotBeNullOrEmpty();
        row.AverageScorePercent.Should().Be(100m);
        row.LastActivityAt.Should().NotBeNull();

        var draftRow = rows.Single(r => r.Summary.LearningPathId == draft.Summary.LearningPathId);
        draftRow.CurrentActivityId.Should().BeNull();
        draftRow.BehindActivities.Should().Be(0);
        draftRow.NeedsAttention.Should().BeFalse();

        (await AsTeacher(s => s.ListForTeacherAsync(_classId, "draft"))).Should().ContainSingle()
            .Which.Summary.LearningPathId.Should().Be(draft.Summary.LearningPathId);
        (await AsTeacher(s => s.ListForTeacherAsync(Guid.NewGuid(), null))).Should().BeEmpty();
        await FluentActions.Awaiting(() => AsTeacher(s => s.ListForTeacherAsync(null, "nope"))).Should().ThrowAsync<BadRequestException>();

        _actingUserId = _otherTeacherUserId;
        var (other, otherDb) = Service();
        await using (otherDb)
            (await other.ListForTeacherAsync(null, null)).Should().BeEmpty();

        // Schedule lag is measured against "today": before the start nothing is due, after the end everything is.
        using var read = Db();
        var tree = await new LearningPathRepository(read).GetTreeAsync(running.Summary.LearningPathId);
        var names = new LearningPathDisplayNames(new Dictionary<Guid, string>(), new Dictionary<Guid, (string, string?)>());
        var before = LearningPathMapping.ToTracking(tree!, names, Monday.AddDays(-1));
        before.ExpectedActivities.Should().Be(0);
        before.NeedsAttention.Should().BeFalse();
        before.StudentName.Should().Be("Học sinh");
        var after = LearningPathMapping.ToTracking(tree!, names, Monday.AddDays(60));
        after.ExpectedActivities.Should().Be(row.Summary.TotalActivities);
        after.BehindActivities.Should().Be(row.Summary.TotalActivities - 1);
        after.NeedsAttention.Should().BeTrue();
    }

    [Fact]
    public async Task Access_rules_are_enforced()
    {
        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input()));
        var pathId = created.Summary.LearningPathId;
        await AsTeacher(s => s.PublishAsync(pathId));

        _actingUserId = _otherTeacherUserId;
        var (other, db1) = Service();
        await using (db1)
            await FluentActions.Awaiting(() => other.GetForTeacherAsync(pathId)).Should().ThrowAsync<ForbiddenException>();

        _actingUserId = _otherStudentUserId;
        var (stranger, db2) = Service();
        await using (db2)
        {
            await FluentActions.Awaiting(() => stranger.GetMineAsync(pathId)).Should().ThrowAsync<NotFoundException>();
            await FluentActions.Awaiting(() => stranger.GetReportAsync(pathId)).Should().ThrowAsync<NotFoundException>();
        }

        // Only the available activity can be submitted.
        var locked = All(created)[1];
        await FluentActions.Awaiting(() => AsStudent(s => s.SubmitActivityAsync(locked.ActivityId, new ActivitySubmission(null, null, null))))
            .Should().ThrowAsync<BadRequestException>();

        // Published paths cannot be deleted; archived ones disappear for the student.
        await FluentActions.Awaiting(() => AsTeacher(async s => { await s.DeleteAsync(pathId); return 0; }))
            .Should().ThrowAsync<BadRequestException>();
        await AsTeacher(s => s.ArchiveAsync(pathId));
        (await AsStudent(s => s.ListMineAsync())).Should().BeEmpty();
        await AsTeacher(async s => { await s.DeleteAsync(pathId); return 0; });
        (await AsTeacher(s => s.ListForStudentAsync(_classId, _studentId))).Should().BeEmpty();
    }

    [Fact]
    public async Task Teacher_edits_only_untouched_activities()
    {
        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input(preTest: false)));
        var pathId = created.Summary.LearningPathId;
        var quiz = All(created).First(a => a.Kind == LearningActivityKinds.Quiz);
        var flash = All(created).First(a => a.Kind == LearningActivityKinds.Flashcard);
        var checkpoint = All(created).First(a => a.Kind == LearningActivityKinds.Checkpoint);

        var edited = await AsTeacher(s => s.UpdateActivityAsync(checkpoint.ActivityId,
            new UpdateLearningActivityInput("Kiểm tra nhỏ", null, 60m, 4, null, null)));
        var editedCheckpoint = All(edited).Single(a => a.ActivityId == checkpoint.ActivityId);
        editedCheckpoint.Title.Should().Be("Kiểm tra nhỏ");
        editedCheckpoint.PassThresholdPercent.Should().Be(60m);
        editedCheckpoint.MaxAttempts.Should().Be(4);
        await FluentActions.Awaiting(() => AsTeacher(s => s.UpdateActivityAsync(quiz.ActivityId,
            new UpdateLearningActivityInput(null, null, 50m, null, null, null)))).Should().ThrowAsync<BadRequestException>();

        // Replace one question: a different bank question at the same level, never one already in the path.
        var before = LearningContentJson.Deserialize<QuizContent>(StoredActivity(quiz.ActivityId).ContentJson)!;
        var removed = before.Questions[0];
        await AsTeacher(s => s.ReplaceQuestionsAsync(quiz.ActivityId, [removed.Id], refill: true));
        var after = LearningContentJson.Deserialize<QuizContent>(StoredActivity(quiz.ActivityId).ContentJson)!;
        after.Questions.Should().HaveCount(before.Questions.Count);
        after.Questions.Should().NotContain(q => q.SourceQuestionId == removed.SourceQuestionId);
        after.Questions.Last().Level.Should().Be(removed.Level);

        // Remove without refill raises the missing count.
        await AsTeacher(s => s.ReplaceQuestionsAsync(quiz.ActivityId, [after.Questions[0].Id], refill: false));
        StoredActivity(quiz.ActivityId).MissingItemCount.Should().Be(quiz.MissingItemCount + 1);

        // Flashcards: knowledge must belong to the lesson.
        await AsTeacher(s => s.SetFlashcardsAsync(flash.ActivityId,
            [new FlashcardInput(_knowledgeA[0].CurriculumNodeId, "Δ là gì?", "b² − 4ac", null, null, null)]));
        StoredActivity(flash.ActivityId).ContentSource.Should().Be(LearningContentSources.Teacher);
        await FluentActions.Awaiting(() => AsTeacher(s => s.SetFlashcardsAsync(flash.ActivityId,
                [new FlashcardInput(_knowledgeB[0].CurriculumNodeId, "Sai bài", "x", null, null, null)])))
            .Should().ThrowAsync<BadRequestException>();

        // Once the student started an activity it is frozen.
        await AsTeacher(s => s.PublishAsync(pathId));
        var first = All(created).First();
        await AsStudent(s => s.SubmitActivityAsync(first.ActivityId, new ActivitySubmission(null, null, [])));
        await FluentActions.Awaiting(() => AsTeacher(s => s.UpdateActivityAsync(first.ActivityId,
            new UpdateLearningActivityInput("x", null, null, null, null, null)))).Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Teacher_keeps_fewer_cards_and_pairs_than_requested()
    {
        UseMixedHistory();
        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input(preTest: false)));
        var flash = All(created).First(a => a.Kind == LearningActivityKinds.Flashcard);
        var node = _knowledgeA[0].CurriculumNodeId;
        var sourceCard = Guid.NewGuid();

        // Saving fewer cards than asked for is allowed: the activity then has exactly those and is no longer "missing".
        await AsTeacher(s => s.SetFlashcardsAsync(flash.ActivityId,
        [
            new FlashcardInput(node, "Δ là gì?", "Δ = b² − 4ac", null, null, null, "b² − 4ac", sourceCard),
            new FlashcardInput(node, "Nghiệm kép", "Δ = 0", null, null, null),
        ]));
        var stored = StoredActivity(flash.ActivityId);
        stored.RequestedItemCount.Should().Be(2);
        stored.MissingItemCount.Should().Be(0);
        stored.ContentSource.Should().Be(LearningContentSources.Teacher);
        var cards = LearningContentJson.Deserialize<FlashcardContent>(stored.ContentJson)!.Cards;
        cards[0].Keyword.Should().Be("b² − 4ac");
        cards[0].SourceCardId.Should().Be(sourceCard);
        await FluentActions.Awaiting(() => AsTeacher(s => s.SetFlashcardsAsync(flash.ActivityId, []))).Should().ThrowAsync<BadRequestException>();

        var matching = All(created).FirstOrDefault(a => a.Kind == LearningActivityKinds.Matching);
        matching.Should().NotBeNull("the plan has a matching task for the lesson");
        var id = matching!.ActivityId;

        await AsTeacher(s => s.SetMatchingAsync(id,
        [
            new MatchingPairInput(node, "Δ > 0", "Hai nghiệm"),
            new MatchingPairInput(node, "Δ = 0", "Nghiệm kép", sourceCard),
        ]));
        var pairs = StoredActivity(id);
        pairs.RequestedItemCount.Should().Be(2);
        pairs.MissingItemCount.Should().Be(0);
        pairs.ContentSource.Should().Be(LearningContentSources.Teacher);
        LearningContentJson.Deserialize<MatchingContent>(pairs.ContentJson)!.Pairs.Select(p => p.Right)
            .Should().Equal("Hai nghiệm", "Nghiệm kép");

        // At least two pairs, distinct right sides, and the knowledge must belong to the lesson.
        await FluentActions.Awaiting(() => AsTeacher(s => s.SetMatchingAsync(id, [new MatchingPairInput(node, "A", "x")])))
            .Should().ThrowAsync<BadRequestException>();
        await FluentActions.Awaiting(() => AsTeacher(s => s.SetMatchingAsync(id,
                [new MatchingPairInput(node, "A", "Cùng"), new MatchingPairInput(node, "B", " cùng ")])))
            .Should().ThrowAsync<BadRequestException>();
        await FluentActions.Awaiting(() => AsTeacher(s => s.SetMatchingAsync(id,
                [new MatchingPairInput(_knowledgeB[0].CurriculumNodeId, "A", "x"), new MatchingPairInput(node, "B", "y")])))
            .Should().ThrowAsync<BadRequestException>();
        await FluentActions.Awaiting(() => AsTeacher(s => s.SetMatchingAsync(flash.ActivityId,
                [new MatchingPairInput(node, "A", "x"), new MatchingPairInput(node, "B", "y")])))
            .Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Bank_fill_follows_blueprint_and_manual_picks()
    {
        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input(preTest: false)));
        var pathId = created.Summary.LearningPathId;
        var checkpoint = All(created).First(a => a.Kind == LearningActivityKinds.Checkpoint);
        var stored = LearningContentJson.Deserialize<QuizContent>(StoredActivity(checkpoint.ActivityId).ContentJson)!;
        var removed = stored.Questions.Take(2).ToList();

        // Two slots emptied → the checkpoint is incomplete.
        await AsTeacher(s => s.ReplaceQuestionsAsync(checkpoint.ActivityId, removed.Select(q => q.Id).ToList(), refill: false));

        // The bank view lists fitting questions with the blueprint, current ones flagged.
        var bank = await AsTeacher(s => s.GetActivityBankAsync(checkpoint.ActivityId));
        bank.MissingItemCount.Should().Be(2);
        bank.Wanted.Values.Sum().Should().Be(checkpoint.RequestedItemCount);
        bank.Questions.Count(q => q.InActivity).Should().Be(stored.Questions.Count - 2);
        bank.Questions.Should().OnlyContain(q => _knowledgeA.Select(k => k.CurriculumNodeId).Contains(q.KnowledgeNodeId)
                                                 || _knowledgeB.Select(k => k.CurriculumNodeId).Contains(q.KnowledgeNodeId));

        // Auto-fill puts back the same levels, with questions not used anywhere in the path.
        var filled = await AsTeacher(s => s.FillActivityFromBankAsync(checkpoint.ActivityId));
        filled.ItemsAdded.Should().Be(2);
        filled.StillMissing.Should().Be(0);
        var after = LearningContentJson.Deserialize<QuizContent>(StoredActivity(checkpoint.ActivityId).ContentJson)!;
        after.Questions.GroupBy(q => q.Level).ToDictionary(g => g.Key, g => g.Count())
            .Should().BeEquivalentTo(stored.Questions.GroupBy(q => q.Level).ToDictionary(g => g.Key, g => g.Count()));
        after.Questions.Select(q => q.SourceQuestionId).Should().OnlyHaveUniqueItems();

        // Manual pick: the teacher adds a question they chose; the activity grows by one.
        var pick = bank.Questions.First(q => !q.InActivity && !q.UsedElsewhereInPath
                                             && after.Questions.All(a => a.SourceQuestionId != q.BankQuestionId));
        var grown = await AsTeacher(s => s.AddBankQuestionsAsync(checkpoint.ActivityId, [pick.BankQuestionId]));
        All(grown).Single(a => a.ActivityId == checkpoint.ActivityId).RequestedItemCount.Should().Be(checkpoint.RequestedItemCount + 1);

        // Shrinking below the questions it holds is refused; growing leaves a gap to fill.
        await FluentActions.Awaiting(() => AsTeacher(s => s.UpdateActivityAsync(checkpoint.ActivityId,
            new UpdateLearningActivityInput(null, null, null, null, null, null, 1)))).Should().ThrowAsync<BadRequestException>();

        var published = await AsTeacher(s => s.PublishAsync(pathId));
        published.Path.Summary.Status.Should().Be(LearningPathStatuses.Published);
        published.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void Quiz_matching_view_needs_single_answer_mcqs_with_distinct_answers()
    {
        QuizQuestion Mcq(string stem, string answer) => new(
            Guid.NewGuid(), Guid.NewGuid(), null, null, CognitiveLevel.Recognize, "MCQ", stem,
            [new QuizOption(Guid.NewGuid(), answer, true), new QuizOption(Guid.NewGuid(), "khác", false)], []);

        var ok = new QuizContent([Mcq("1 + 1", "2"), Mcq("2 + 1", "3"), Mcq("2 + 2", "4")]);
        var (left, right) = LearningPathMapping.MatchingFromQuiz(ok, Guid.NewGuid());
        left.Should().HaveCount(3);
        right.Should().HaveCount(3);

        LearningPathMapping.MatchingFromQuiz(new QuizContent([Mcq("a", "x"), Mcq("b", "x")]), Guid.NewGuid()).Left.Should().BeNull();
        LearningPathMapping.MatchingFromQuiz(new QuizContent([Mcq("a", "x")]), Guid.NewGuid()).Left.Should().BeNull();
    }

    [Fact]
    public async Task Ai_calls_apply_only_safe_output()
    {
        // Empty bank for lesson B's knowledge → missing questions to fill.
        await using (var db = Db())
        {
            var ids = _knowledgeB.Select(k => (Guid?)k.CurriculumNodeId).ToList();
            foreach (var q in db.AssignmentQuestions.Where(q => ids.Contains(q.CurriculumNodeId)))
                q.IsDeleted = true;
            await db.SaveChangesAsync();
        }

        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input(preTest: false)));
        var pathId = created.Summary.LearningPathId;
        var stageB = created.Stages.Single(s => s.CurriculumNodeId == _lessonB.CurriculumNodeId);
        stageB.Sessions.SelectMany(s => s.Activities).Where(a => LearningActivityKinds.UsesQuestions(a.Kind))
            .Should().OnlyContain(a => a.MissingItemCount == a.RequestedItemCount);

        // 1) Flashcards: unknown nodes dropped.
        _ai.Setup(x => x.GenerateContentAsync(It.IsAny<LearningPathAiRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LearningPathAiRequest r, CancellationToken _) => new LearningPathAiResponse(
                "Lý do AI",
                r.Stages.Select(st => new LearningPathAiStageContent(st.StageKey,
                [
                    new LearningPathAiFlashcard(st.Knowledge[0].NodeId, "Hỏi AI", "Đáp AI", null, "Lỗi hay gặp", null),
                    new LearningPathAiFlashcard(Guid.NewGuid(), "Bịa", "Bịa", null, null, null)
                ])).ToList(),
                []));
        var enriched = await AsTeacher(s => s.EnrichWithAiAsync(pathId));
        enriched.Summary.AiEnriched.Should().BeTrue();
        enriched.Rationale.Should().Be("Lý do AI");
        var flash = All(enriched).First(a => a.Kind == LearningActivityKinds.Flashcard);
        flash.ContentSource.Should().Be(LearningContentSources.Ai);
        LearningContentJson.Deserialize<FlashcardContent>(StoredActivity(flash.ActivityId).ContentJson)!.Cards
            .Should().ContainSingle().Which.Front.Should().Be("Hỏi AI");

        // 2) Gap-fill: valid questions added, broken ones rejected, missing count shrinks.
        _ai.Setup(x => x.GenerateQuestionsAsync(It.IsAny<LearningPathAiQuestionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LearningPathAiQuestionRequest r, CancellationToken _) => new LearningPathAiQuestionResponse(
                r.Slots.Select(slot => new LearningPathAiQuestionSlotResult(slot.SlotKey,
                    slot.Targets.Select((t, i) => new LearningPathAiGeneratedQuestion(
                        t.KnowledgeNodeId, $"{slot.SlotKey} câu {i}", [new("A", "1"), new("B", "2")], i == 0 ? ["Z"] : ["A"], "Lời giải"))
                    .ToList())).ToList()));
        var filled = await AsTeacher(s => s.FillMissingQuestionsWithAiAsync(pathId));
        filled.ItemsAdded.Should().BeGreaterThan(0);
        filled.ItemsRejected.Should().BeGreaterThan(0, "the first question of every slot has an unknown answer label");
        var bActivities = filled.Path.Stages.Single(s => s.StageId == stageB.StageId).Sessions.SelectMany(s => s.Activities)
            .Where(a => LearningActivityKinds.UsesQuestions(a.Kind)).ToList();
        bActivities.Should().OnlyContain(a => a.MissingItemCount < a.RequestedItemCount);
        bActivities.Should().Contain(a => a.ContentSource == LearningContentSources.Ai);
        var aiQuestions = bActivities.SelectMany(a => LearningContentJson.Deserialize<QuizContent>(StoredActivity(a.ActivityId).ContentJson)!.Questions).ToList();
        aiQuestions.Should().OnlyContain(q => q.Source == LearningContentSources.Ai && q.LessonNodeId == _lessonB.CurriculumNodeId);
        aiQuestions.Should().OnlyContain(q => q.Options.Count(o => o.IsCorrect) == 1);

        // 3) Hints: answer-quoting hints dropped.
        _ai.Setup(x => x.GenerateHintsAsync(It.IsAny<LearningPathAiHintRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LearningPathAiHintRequest r, CancellationToken _) => new LearningPathAiHintResponse(
                r.Questions.Select(q => new LearningPathAiHintItem(q.QuestionKey, ["Nhớ lại định nghĩa", $"Chọn {q.CorrectOptions[0]}"])).ToList()));
        var hinted = await AsTeacher(s => s.GenerateHintsWithAiAsync(pathId));
        hinted.ActivitiesUpdated.Should().BeGreaterThan(0);
        var quiz = All(hinted.Path).First(a => a.Kind == LearningActivityKinds.Quiz && a.HintsAllowed > 0);
        var hints = LearningContentJson.Deserialize<QuizContent>(StoredActivity(quiz.ActivityId).ContentJson)!.Questions
            .SelectMany(q => q.Hints).ToList();
        hints.Should().NotBeEmpty();
        hints.Should().OnlyContain(h => h == "Nhớ lại định nghĩa");

        // AI failure surfaces as 503 and changes nothing.
        _ai.Setup(x => x.GenerateHintsAsync(It.IsAny<LearningPathAiHintRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ServiceUnavailableException("down"));
        await FluentActions.Awaiting(() => AsTeacher(s => s.GenerateHintsWithAiAsync(pathId))).Should().NotThrowAsync(
            "no question is left without hints, so AI is not even called");
    }

    [Fact]
    public async Task Flashcard_review_moves_cards_between_boxes()
    {
        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input(preTest: false)));
        var pathId = created.Summary.LearningPathId;
        await AsTeacher(s => s.PublishAsync(pathId));
        var flash = All(created).First();
        flash.Kind.Should().Be(LearningActivityKinds.Flashcard);
        var deck = LearningContentJson.Deserialize<FlashcardContent>(StoredActivity(flash.ActivityId).ContentJson)!;
        await AsStudent(s => s.SubmitActivityAsync(flash.ActivityId, new ActivitySubmission(null, null, [deck.Cards[0].Id])));

        var card = deck.Cards[1].Id;
        await FluentActions.Awaiting(() => AsStudent(s => s.ReviewFlashcardAsync(pathId, card, true)))
            .Should().ThrowAsync<BadRequestException>("not due yet");

        await using (var db = Db())
        {
            foreach (var r in db.LearningFlashcardReviews)
                r.DueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2));
            await db.SaveChangesAsync();
        }

        var queue = await AsStudent(s => s.GetDueFlashcardsAsync(pathId));
        queue.DueCount.Should().Be(deck.Cards.Count);
        queue.Due.First().Box.Should().Be(1, "forgotten cards come first");
        queue.CardsPerBox[2].Should().Be(1);

        var up = await AsStudent(s => s.ReviewFlashcardAsync(pathId, card, true));
        up.Box.Should().Be(2);
        up.RemainingDue.Should().Be(deck.Cards.Count - 1);
        var down = await AsStudent(s => s.ReviewFlashcardAsync(pathId, deck.Cards[0].Id, false));
        down.Box.Should().Be(1);
    }

    // ── Publish fills gaps ──────────────────────────────────────────────────

    private async Task RemoveBankQuestionsAsync(IEnumerable<CurriculumNode> knowledge)
    {
        await using var db = Db();
        var ids = knowledge.Select(k => (Guid?)k.CurriculumNodeId).ToList();
        foreach (var q in db.AssignmentQuestions.Where(q => ids.Contains(q.CurriculumNodeId)))
            q.IsDeleted = true;
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Publish_tops_up_with_ai_in_capped_calls_and_warns_instead_of_blocking()
    {
        await RemoveBankQuestionsAsync(_knowledgeB);
        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input(preTest: false, weeks: 4)));
        var pathId = created.Summary.LearningPathId;

        // AI answers one verified question per slot, whatever was asked.
        var requests = new List<LearningPathAiQuestionRequest>();
        _ai.Setup(x => x.GenerateQuestionsAsync(It.IsAny<LearningPathAiQuestionRequest>(), It.IsAny<CancellationToken>()))
            .Callback((LearningPathAiQuestionRequest r, CancellationToken _) => requests.Add(r))
            .ReturnsAsync((LearningPathAiQuestionRequest r, CancellationToken _) => new LearningPathAiQuestionResponse(
                r.Slots.Select(slot => new LearningPathAiQuestionSlotResult(slot.SlotKey,
                [
                    new LearningPathAiGeneratedQuestion(slot.Targets[0].KnowledgeNodeId, $"AI {slot.SlotKey}",
                        [new("A", "Đúng"), new("B", "Sai")], ["A"], null)
                ])).ToList()));

        var result = await AsTeacher(s => s.PublishAsync(pathId));

        result.Path.Summary.Status.Should().Be(LearningPathStatuses.Published);
        result.QuestionsFromAi.Should().BeGreaterThan(0);
        result.AiNote.Should().BeNull();
        requests.Should().NotBeEmpty();
        requests.Should().OnlyContain(r => r.Slots.Count <= 20 && r.Slots.All(s => s.Targets.Count >= 1 && s.Targets.Count <= 20),
            "AI-Services rejects more than 20 slots / 20 targets per call");
        requests.Count.Should().BeInRange(2, 3, "the first call cannot hold every gap; publishing makes at most 3");
        static HashSet<string> ActivitiesOf(LearningPathAiQuestionRequest r) => r.Slots.Select(s => s.SlotKey.Split(':')[0]).ToHashSet();
        ActivitiesOf(requests[1]).Except(ActivitiesOf(requests[0])).Should().NotBeEmpty(
            "a later call moves on to activities not asked yet instead of repeating the first ones");
        result.Warnings.Should().NotBeEmpty("one question per slot leaves most lesson-B activities short")
            .And.OnlyContain(w => w.Contains("còn thiếu"));
        result.Path.Summary.AiEnriched.Should().BeTrue();

        // Whatever went out has questions the student can answer.
        foreach (var activity in All(result.Path).Where(a => LearningActivityKinds.UsesQuestions(a.Kind)))
            LearningContentJson.Deserialize<QuizContent>(StoredActivity(activity.ActivityId).ContentJson)!.Questions.Should().NotBeEmpty();
        _notifications.Should().ContainSingle(n => n.EventType == NotificationEventTypes.LearningPathPublished);
    }

    [Fact]
    public async Task Publish_with_current_questions_skips_bank_and_ai_and_keeps_short_activities()
    {
        await RemoveBankQuestionsAsync(_knowledgeB);
        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input(preTest: false, weeks: 4)));
        var before = All(created).ToDictionary(a => a.ActivityId, a => a.MissingItemCount);
        before.Values.Should().Contain(m => m > 0, "lesson B has no bank questions");

        var result = await AsTeacher(s => s.PublishAsync(created.Summary.LearningPathId, topUp: false));

        result.Path.Summary.Status.Should().Be(LearningPathStatuses.Published);
        result.QuestionsFromBank.Should().Be(0);
        result.QuestionsFromAi.Should().Be(0);
        result.AiNote.Should().BeNull();
        _ai.Verify(x => x.GenerateQuestionsAsync(It.IsAny<LearningPathAiQuestionRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        result.Warnings.Should().NotBeEmpty().And.OnlyContain(w => w.Contains("còn thiếu"));
        // Short activities keep their questions; only the empty ones are dropped.
        foreach (var activity in All(result.Path).Where(a => LearningActivityKinds.UsesQuestions(a.Kind)))
            LearningContentJson.Deserialize<QuizContent>(StoredActivity(activity.ActivityId).ContentJson)!.Questions.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Publish_without_any_question_drops_empty_tests_and_the_pre_test()
    {
        await RemoveBankQuestionsAsync(_knowledgeA.Concat(_knowledgeB));
        _ai.Setup(x => x.GenerateQuestionsAsync(It.IsAny<LearningPathAiQuestionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ServiceUnavailableException("AI down"));
        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input(preTest: true)));
        created.Summary.HasPreTest.Should().BeTrue();

        var result = await AsTeacher(s => s.PublishAsync(created.Summary.LearningPathId));

        result.AiNote.Should().Contain("Chưa sinh bù");
        result.DroppedActivities.Should().NotBeEmpty();
        result.Path.Summary.HasPreTest.Should().BeFalse();
        result.Path.Stages.Should().NotContain(s => s.Strategy == StageStrategies.PreTest || s.Strategy == StageStrategies.FinalTest);
        All(result.Path).Should().NotContain(a => LearningActivityKinds.UsesQuestions(a.Kind));
        All(result.Path).Should().OnlyContain(a => a.Kind == LearningActivityKinds.Flashcard || a.Kind == LearningActivityKinds.Matching);
        All(result.Path).Select(a => a.OrderIndex).Should().Equal(Enumerable.Range(1, All(result.Path).Count));
        result.Path.Stages.Should().OnlyContain(s => s.Sessions.Count > 0 && s.Sessions.All(x => x.Activities.Count > 0));

        // The student starts on the first remaining activity.
        var mine = await AsStudent(s => s.GetMineAsync(created.Summary.LearningPathId));
        Next(mine).Kind.Should().Be(LearningActivityKinds.Flashcard);
    }

    [Fact]
    public async Task Pre_test_replan_with_an_exhausted_bank_drops_empty_tasks_instead_of_blocking_the_student()
    {
        UseMixedHistory();
        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input()));
        var pathId = created.Summary.LearningPathId;
        await AsTeacher(s => s.PublishAsync(pathId));

        // Every bank question left on lesson A goes away: the rebuild after the pre-test finds nothing unused.
        await RemoveBankQuestionsAsync(_knowledgeA);

        var mine = await AsStudent(s => s.GetMineAsync(pathId));
        var preId = Next(mine).ActivityId;
        var pre = await AsStudent(s => s.SubmitActivityAsync(preId, Answer(preId, q => q.LessonNodeId == _lessonA.CurriculumNodeId)));
        pre.PlanChanges.Should().Contain(c => c.Contains("Bỏ qua"));

        // Nothing empty was stored as a live activity (not even rows created and dropped in the same request).
        await using (var db = Db())
        {
            var live = db.LearningPathActivities.AsNoTracking().Where(a => a.LearningPathId == pathId).ToList()
                .Where(a => LearningActivityKinds.UsesQuestions(a.Kind))
                .Select(a => (a.Title, Count: LearningContentJson.Deserialize<QuizContent>(a.ContentJson)!.Questions.Count))
                .ToList();
            live.Should().NotContain(a => a.Count == 0);
        }

        // The student can do every activity that is left, one after the other.
        for (var guard = 0; guard < 100; guard++)
        {
            var detail = await AsTeacher(s => s.GetForTeacherAsync(pathId));
            if (detail.Summary.Status != LearningPathStatuses.Published)
                break;
            var next = Next(detail);
            var stored = StoredActivity(next.ActivityId);
            var submission = next.Kind switch
            {
                LearningActivityKinds.Flashcard => new ActivitySubmission(null, null, []),
                LearningActivityKinds.Matching => MatchAll(next.ActivityId),
                _ => Answer(next.ActivityId, _ => true)
            };
            if (LearningActivityKinds.UsesQuestions(next.Kind))
                LearningContentJson.Deserialize<QuizContent>(stored.ContentJson)!.Questions.Should().NotBeEmpty(next.Title);
            await AsStudent(s => s.SubmitActivityAsync(next.ActivityId, submission));
        }

        (await AsTeacher(s => s.GetForTeacherAsync(pathId))).Summary.Status.Should().Be(LearningPathStatuses.Completed);
    }

    // ── Knowledge cards ─────────────────────────────────────────────────────

    private (LearningKnowledgeCardService Service, ApplicationDbContext Db) CardService()
    {
        var db = Db();
        var currentUser = new Mock<ICurrentUser>();
        currentUser.SetupGet(x => x.IsAuthenticated).Returns(true);
        currentUser.SetupGet(x => x.UserId).Returns(() => _actingUserId);
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdWithProfilesAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, bool _, CancellationToken _) => UserOf(id));
        var curriculum = new Mock<ICurriculumRepository>();
        curriculum.Setup(x => x.ListByIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, CancellationToken _) => _nodes.Where(n => ids.Contains(n.CurriculumNodeId)).ToList());
        curriculum.Setup(x => x.ListNodesAsync(_subjectId, "Grade10", _seriesId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _nodes);
        var subjects = new Mock<ISubjectRepository>();
        subjects.Setup(x => x.GetByIdAsync(_subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Subject { SubjectId = _subjectId, SubjectName = "Toán" });
        var service = new LearningKnowledgeCardService(
            new LearningPathRepository(db), curriculum.Object, subjects.Object, users.Object, currentUser.Object, db,
            _ai.Object, NullLogger<LearningKnowledgeCardService>.Instance);
        return (service, db);
    }

    private async Task<T> AsCardTeacher<T>(Func<LearningKnowledgeCardService, Task<T>> call)
    {
        _actingUserId = _teacherUserId;
        var (service, db) = CardService();
        await using (db)
            return await call(service);
    }

    private KnowledgeCardInput Card(CurriculumNode knowledge, string term, string definition,
        string? match = null, string? keyword = null, bool approved = true) =>
        new(knowledge.CurriculumNodeId, term, definition, match, keyword, null, null, null, approved);

    [Fact]
    public async Task Approved_knowledge_cards_feed_flashcards_matching_and_fill_blank()
    {
        var delta = await AsCardTeacher(s => s.CreateAsync(Card(_knowledgeA[0], "Biệt thức", "Δ = b² − 4ac", "b² − 4ac", "b² − 4ac")));
        await AsCardTeacher(s => s.CreateAsync(Card(_knowledgeA[1], "Nghiệm kép", "Khi Δ = 0 phương trình có nghiệm kép", "Δ = 0", "nghiệm kép")));
        await AsCardTeacher(s => s.CreateAsync(Card(_knowledgeA[2], "Thẻ nháp", "Chưa duyệt", approved: false)));

        // Validation: the blank keyword must be part of the definition.
        await FluentActions.Awaiting(() => AsCardTeacher(s => s.CreateAsync(Card(_knowledgeA[0], "x", "định nghĩa", keyword: "không có"))))
            .Should().ThrowAsync<BadRequestException>();
        await FluentActions.Awaiting(() => AsCardTeacher(s => s.CreateAsync(Card(_lessonA, "x", "y"))))
            .Should().ThrowAsync<BadRequestException>("cards hang on knowledge nodes only");

        var lesson = await AsCardTeacher(s => s.GetLessonAsync(_lessonA.CurriculumNodeId));
        lesson.Knowledge.Should().HaveCount(3);
        lesson.Knowledge.SelectMany(k => k.Cards).Should().HaveCount(3);

        UseMixedHistory();
        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input(preTest: false)));
        var stageA = created.Stages.Single(s => s.CurriculumNodeId == _lessonA.CurriculumNodeId);
        var flash = stageA.Sessions.SelectMany(s => s.Activities).First(a => a.Kind == LearningActivityKinds.Flashcard);
        flash.ContentSource.Should().Be(LearningContentSources.KnowledgeCard);
        var deck = LearningContentJson.Deserialize<FlashcardContent>(StoredActivity(flash.ActivityId).ContentJson)!;
        deck.Cards.Should().Contain(c => c.Front == "Biệt thức" && c.Keyword == "b² − 4ac" && c.SourceCardId == delta.CardId);
        deck.Cards.Should().Contain(c => c.Front == "Nghiệm kép" && c.Keyword == "nghiệm kép");
        deck.Cards.Should().NotContain(c => c.Front == "Thẻ nháp", "drafts are not approved");
        deck.Cards.Should().Contain(c => c.KnowledgeNodeId == _knowledgeA[2].CurriculumNodeId && c.SourceCardId == null,
            "knowledge without an approved card keeps its curriculum card");

        var matching = stageA.Sessions.SelectMany(s => s.Activities).FirstOrDefault(a => a.Kind == LearningActivityKinds.Matching);
        if (matching is not null)
        {
            var pairs = LearningContentJson.Deserialize<MatchingContent>(StoredActivity(matching.ActivityId).ContentJson)!.Pairs;
            pairs.Should().Contain(p => p.Left == "Biệt thức" && p.Right == "b² − 4ac");
            pairs.Should().Contain(p => p.Left == "Nghiệm kép" && p.Right == "Δ = 0");
        }

        // Editing a card and refreshing updates untouched activities; deleting it falls back to the curriculum.
        await AsCardTeacher(s => s.UpdateAsync(delta.CardId, Card(_knowledgeA[0], "Delta", "Δ = b² − 4ac", "b² − 4ac", "4ac")));
        var refreshed = await AsTeacher(s => s.RefreshCardsAsync(created.Summary.LearningPathId));
        refreshed.ActivitiesUpdated.Should().BeGreaterThan(0);
        LearningContentJson.Deserialize<FlashcardContent>(StoredActivity(flash.ActivityId).ContentJson)!.Cards
            .Should().Contain(c => c.Front == "Delta" && c.Keyword == "4ac");
        (await AsTeacher(s => s.RefreshCardsAsync(created.Summary.LearningPathId))).ActivitiesUpdated
            .Should().Be(0, "nothing changed since the last refresh");

        await AsCardTeacher(async s => { await s.DeleteAsync(delta.CardId); return 0; });
        await AsTeacher(s => s.RefreshCardsAsync(created.Summary.LearningPathId));
        LearningContentJson.Deserialize<FlashcardContent>(StoredActivity(flash.ActivityId).ContentJson)!.Cards
            .Should().NotContain(c => c.Front == "Delta");

        // Another teacher cannot see or change the cards.
        _actingUserId = _otherTeacherUserId;
        var (other, otherDb) = CardService();
        await using (otherDb)
        {
            (await other.GetLessonAsync(_lessonA.CurriculumNodeId)).Knowledge.SelectMany(k => k.Cards).Should().BeEmpty();
            var draftId = lesson.Knowledge.SelectMany(k => k.Cards).Single(c => !c.IsApproved).CardId;
            await FluentActions.Awaiting(() => other.ApproveAsync([draftId])).Should().ThrowAsync<NotFoundException>();
        }
    }

    [Fact]
    public async Task Ai_drafts_cards_that_need_approval()
    {
        _ai.Setup(x => x.GenerateContentAsync(It.IsAny<LearningPathAiRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((LearningPathAiRequest r, CancellationToken _) => new LearningPathAiResponse(null,
            [
                new LearningPathAiStageContent(r.Stages[0].StageKey,
                [
                    new LearningPathAiFlashcard(_knowledgeA[0].CurriculumNodeId, "Hệ số a", "Hệ số của x²", null, null, null),
                    new LearningPathAiFlashcard(_knowledgeA[0].CurriculumNodeId, "hệ số  A", "Trùng thuật ngữ", null, null, null),
                    new LearningPathAiFlashcard(_knowledgeB[0].CurriculumNodeId, "Sai bài", "x", null, null, null)
                ])
            ], []));

        var draft = await AsCardTeacher(s => s.DraftWithAiAsync(_lessonA.CurriculumNodeId));
        draft.Created.Should().Be(1, "duplicate terms and other lessons' nodes are dropped");
        var card = draft.Lesson.Knowledge.SelectMany(k => k.Cards).Single();
        card.IsApproved.Should().BeFalse();
        card.Source.Should().Be(KnowledgeCardSources.Ai);

        (await AsCardTeacher(s => s.ApproveAsync([card.CardId]))).Should().Be(1);
        (await AsCardTeacher(s => s.GetLessonAsync(_lessonA.CurriculumNodeId))).Knowledge.SelectMany(k => k.Cards)
            .Should().ContainSingle().Which.IsApproved.Should().BeTrue();
    }

    [Fact]
    public async Task Shared_bank_cards_and_questions_are_used_by_every_teacher_but_edited_by_none()
    {
        var sharedCardId = Guid.NewGuid();
        var sharedQuestionId = Guid.NewGuid();
        await using (var db = Db())
        {
            db.LearningKnowledgeCards.Add(new LearningKnowledgeCard
            {
                CardId = sharedCardId, TeacherId = null, KnowledgeNodeId = _knowledgeA[2].CurriculumNodeId,
                Term = "Thẻ chung", Definition = "Định nghĩa chung", IsApproved = true
            });
            db.LearningSharedQuestions.Add(new LearningSharedQuestion
            {
                QuestionId = sharedQuestionId, KnowledgeNodeId = _knowledgeA[0].CurriculumNodeId,
                CognitiveLevel = CognitiveLevel.Recognize, QuestionType = "MCQ", Content = "Câu kho chung",
                Options =
                [
                    new LearningSharedQuestionOption { Content = "Đúng", IsCorrect = true, OrderIndex = 1 },
                    new LearningSharedQuestionOption { Content = "Sai", IsCorrect = false, OrderIndex = 2 }
                ]
            });
            await db.SaveChangesAsync();
        }

        // Own cards come first, shared ones after; the shared card is marked and read-only.
        await AsCardTeacher(s => s.CreateAsync(Card(_knowledgeA[2], "Thẻ riêng", "Định nghĩa riêng")));
        var cards = (await AsCardTeacher(s => s.GetLessonAsync(_lessonA.CurriculumNodeId)))
            .Knowledge.Single(k => k.KnowledgeNodeId == _knowledgeA[2].CurriculumNodeId).Cards;
        cards.Select(c => c.Term).Should().Equal("Thẻ riêng", "Thẻ chung");
        cards.Single(c => c.CardId == sharedCardId).IsShared.Should().BeTrue();
        await FluentActions.Awaiting(() => AsCardTeacher(s => s.UpdateAsync(sharedCardId, Card(_knowledgeA[2], "x", "y"))))
            .Should().ThrowAsync<BadRequestException>();
        await FluentActions.Awaiting(() => AsCardTeacher(async s => { await s.DeleteAsync(sharedCardId); return 0; }))
            .Should().ThrowAsync<BadRequestException>();

        _actingUserId = _otherTeacherUserId;
        var (other, otherDb) = CardService();
        await using (otherDb)
            (await other.GetLessonAsync(_lessonA.CurriculumNodeId)).Knowledge.SelectMany(k => k.Cards)
                .Should().ContainSingle().Which.CardId.Should().Be(sharedCardId, "another teacher sees the shared card, not the private one");

        // The path builder and the activity bank picker see the shared question next to the teacher's own.
        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input(preTest: false)));
        var quiz = All(created).First(a => a.Kind == LearningActivityKinds.Quiz
                                           && created.Stages.Single(st => st.Sessions.Any(x => x.Activities.Any(y => y.ActivityId == a.ActivityId)))
                                               .CurriculumNodeId == _lessonA.CurriculumNodeId);
        var bank = await AsTeacher(s => s.GetActivityBankAsync(quiz.ActivityId));
        bank.Questions.Should().Contain(q => q.BankQuestionId == sharedQuestionId && q.IsShared);
        bank.Questions.Where(q => q.BankQuestionId != sharedQuestionId).Should().OnlyContain(q => !q.IsShared);
    }

    [Fact]
    public async Task Short_match_text_is_shown_in_the_matching_view_and_kept_on_the_bank_question()
    {
        var created = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input(preTest: false)));
        var pathId = created.Summary.LearningPathId;
        var quiz = All(created).First(a => a.Kind == LearningActivityKinds.Quiz);
        var question = LearningContentJson.Deserialize<QuizContent>(StoredActivity(quiz.ActivityId).ContentJson)!.Questions[0];

        await FluentActions.Awaiting(() => AsTeacher(s => s.SetQuestionMatchTextAsync(quiz.ActivityId, question.Id, new string('x', 201))))
            .Should().ThrowAsync<BadRequestException>();
        await AsTeacher(s => s.SetQuestionMatchTextAsync(quiz.ActivityId, question.Id, "  Ngắn  "));

        LearningContentJson.Deserialize<QuizContent>(StoredActivity(quiz.ActivityId).ContentJson)!.Questions[0].MatchText.Should().Be("Ngắn");
        await using (var db = Db())
            db.AssignmentQuestions.Single(q => q.QuestionId == question.SourceQuestionId).MatchingText.Should().Be("Ngắn");

        // The bank answers of the seed are all "Đúng", so the quiz view only pairs when the texts differ: a later path
        // picks the saved text up from the bank question.
        var again = await AsTeacher(s => s.CreateAsync(_classId, _studentId, Input(preTest: false)));
        All(again).Where(a => LearningActivityKinds.UsesQuestions(a.Kind))
            .SelectMany(a => LearningContentJson.Deserialize<QuizContent>(StoredActivity(a.ActivityId).ContentJson)!.Questions)
            .Where(q => q.SourceQuestionId == question.SourceQuestionId)
            .Should().OnlyContain(q => q.MatchText == "Ngắn");

        // Clearing it.
        await AsTeacher(s => s.SetQuestionMatchTextAsync(quiz.ActivityId, question.Id, null));
        await using (var db = Db())
            db.AssignmentQuestions.Single(q => q.QuestionId == question.SourceQuestionId).MatchingText.Should().BeNull();
        await AsTeacher(s => s.PublishAsync(pathId));
    }
}

internal static class LearningPathTestExtensions
{
    public static Guid SessionIdOf(this LearningActivityDto activity, LearningPathDetailDto detail) =>
        detail.Stages.SelectMany(s => s.Sessions).Single(s => s.Activities.Any(a => a.ActivityId == activity.ActivityId)).SessionId;
}
