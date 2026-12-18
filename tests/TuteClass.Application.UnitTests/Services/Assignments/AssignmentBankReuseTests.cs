using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Services.Assignments;

/// <summary>Giving a bank assignment again ("Giao lại") and taking one out of the bank, on EF InMemory.</summary>
public sealed class AssignmentBankReuseTests
{
    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _teacherId = Guid.NewGuid();
    private readonly Guid _subjectId = Guid.NewGuid();
    private readonly Guid _classA = Guid.NewGuid();
    private readonly Guid _classB = Guid.NewGuid();
    private readonly Guid _classGrade8 = Guid.NewGuid();
    private readonly Guid _otherTeachersClass = Guid.NewGuid();
    private readonly Guid _sessionB = Guid.NewGuid();
    private readonly Guid _sessionGrade8 = Guid.NewGuid();
    private readonly Guid _sessionOther = Guid.NewGuid();
    private readonly Guid _sourceId = Guid.NewGuid();
    private readonly Guid _mcqId = Guid.NewGuid();
    private readonly Mock<INotificationOutboxWriter> _notifications = new();
    private readonly Mock<IObjectStorageService> _storage = new();
    private readonly Dictionary<string, byte[]> _objects = [];

    private ApplicationDbContext Db() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(_dbName).Options);

    private AssignmentService Service(ApplicationDbContext db)
    {
        var users = new Mock<IUserRepository>();
        users.Setup(u => u.GetTeacherProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = _teacherId, UserId = _userId });
        var schedule = new Mock<IScheduleRepository>();
        schedule.Setup(s => s.GetSessionWithDetailsAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, bool _, CancellationToken _) =>
                db.ClassSessions.Include(s => s.Class).Include(s => s.Lesson).AsNoTracking().SingleOrDefault(s => s.SessionId == id));
        var classes = new Mock<IClassRepository>();
        classes.Setup(c => c.GetActiveStudentUserIdsForClassAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Guid.NewGuid()]);
        return AssignmentServiceFactory.Create(MockCurrentUser.CreateAuthenticated(_userId).Object, users.Object,
            new AssignmentRepository(db), classRepository: classes.Object, scheduleRepository: schedule.Object,
            subjectRepository: new SubjectRepository(db), unitOfWork: db, notificationOutboxWriter: _notifications.Object,
            examImportJobRepository: new ExamImportJobRepository(db), objectStorageService: _storage.Object);
    }

    private async Task SeedAsync()
    {
        await using var db = Db();
        ClassEntity Class(Guid id, string name, string grade, Guid teacher) => new()
        {
            ClassId = id, TeacherId = teacher, SubjectId = _subjectId, ClassName = name, NormalizedClassName = name.ToUpperInvariant(),
            GradeLevel = grade, Status = "Active", FeeType = "Monthly"
        };
        db.Classes.AddRange(
            Class(_classA, "Toán 9A", "Grade9", _teacherId),
            Class(_classB, "Toán 9B", "Grade9", _teacherId),
            Class(_classGrade8, "Toán 8A", "Grade8", _teacherId),
            Class(_otherTeachersClass, "Toán 9C", "Grade9", Guid.NewGuid()));
        ClassSession Session(Guid id, Guid classId, int days) => new()
        {
            SessionId = id, ClassId = classId, StartDateTime = DateTime.UtcNow.AddDays(days),
            EndDateTime = DateTime.UtcNow.AddDays(days).AddHours(1), Status = SessionStatus.Scheduled.ToString()
        };
        var original = Session(Guid.NewGuid(), _classA, -7);
        original.Status = SessionStatus.Completed.ToString();
        db.ClassSessions.AddRange(original, Session(_sessionB, _classB, 3), Session(_sessionGrade8, _classGrade8, 3),
            Session(_sessionOther, _otherTeachersClass, 3));
        db.Lessons.Add(new Lesson { SessionId = _sessionB, Title = "Bài 1. Căn bậc hai" });
        db.Assignments.Add(new Assignment
        {
            AssignmentId = _sourceId, ClassId = _classA, SessionId = original.SessionId, Title = "Kiểm tra chương 1",
            Description = "Đề chính thức", IsExam = true, AssignmentType = "Exam", DurationMinutes = 45, TotalScore = 10,
            CreatedByTeacherId = _teacherId, Status = AssignmentStatuses.Closed,
            Questions =
            [
                new AssignmentQuestion
                {
                    QuestionId = _mcqId, QuestionType = "MCQ", Content = "√9 = ?", Score = 4, OrderIndex = 1,
                    CurriculumNodeId = Guid.NewGuid(), CognitiveLevel = CognitiveLevel.Recognize, TagConfirmed = true,
                    PublishedQuestionVersion = 2, PublishedSnapshotHash = "hash", PublishedVisualOperationId = Guid.NewGuid(),
                    Options =
                    [
                        new AssignmentQuestionOption { Content = "3", IsCorrect = true, OrderIndex = 1 },
                        new AssignmentQuestionOption { Content = "9", IsCorrect = false, OrderIndex = 2 }
                    ]
                },
                new AssignmentQuestion { QuestionType = "ESSAY", Content = "Giải phương trình", Score = 6, OrderIndex = 2, TeacherReferenceJson = "{\"status\":\"approved\"}" },
                new AssignmentQuestion { QuestionType = "MCQ", Content = "Câu đã xoá", Score = 1, OrderIndex = 3, IsDeleted = true }
            ],
            Attachments = [new AssignmentAttachment { FileName = "de.pdf", FileType = "pdf", FileUrl = "https://storage.invalid/de.pdf" }]
        });
        await db.SaveChangesAsync();
    }

    private void CaptureUploads()
    {
        _storage.Setup(o => o.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (Stream content, string _, string key, string _, CancellationToken _) =>
            {
                using var buffer = new MemoryStream();
                await content.CopyToAsync(buffer);
                _objects[key] = buffer.ToArray();
                return key;
            });
    }

    private async Task<T> Run<T>(Func<AssignmentService, Task<T>> call)
    {
        await using var db = Db();
        return await call(Service(db));
    }

    private ReuseBankAssignmentInput Input(Guid session, string? title = null) =>
        new(session, DateTime.UtcNow.AddDays(5), 30, title);

    [Fact]
    public async Task Giving_again_makes_an_independent_published_copy_that_stays_out_of_the_bank()
    {
        await SeedAsync();

        var targets = await Run(s => s.GetBankReuseTargetsAsync(_sourceId));
        targets.Select(t => t.ClassId).Should().BeEquivalentTo([_classA, _classB], "same teacher, subject and grade only");
        targets[0].IsOriginalClass.Should().BeTrue();
        targets.Single(t => t.ClassId == _classB).Sessions.Should().ContainSingle()
            .Which.LessonTitle.Should().Be("Bài 1. Căn bậc hai");

        var reused = await Run(s => s.ReuseBankAssignmentAsync(_sourceId, Input(_sessionB, "  Kiểm tra lại  ")));
        reused.ClassId.Should().Be(_classB);
        reused.Title.Should().Be("Kiểm tra lại");
        reused.QuestionCount.Should().Be(2, "deleted questions are not copied");

        await using (var db = Db())
        {
            var copy = await db.Assignments.Include(a => a.Questions).ThenInclude(q => q.Options).Include(a => a.Attachments)
                .SingleAsync(a => a.AssignmentId == reused.AssignmentId);
            copy.Status.Should().Be(AssignmentStatuses.Published);
            copy.SourceAssignmentId.Should().Be(_sourceId);
            copy.SessionId.Should().Be(_sessionB);
            copy.LessonId.Should().NotBeNull();
            copy.DurationMinutes.Should().Be(30);
            copy.IsExam.Should().BeTrue();
            copy.Attachments.Should().ContainSingle(a => a.FileName == "de.pdf");
            var mcq = copy.Questions.Single(q => q.OrderIndex == 1);
            mcq.QuestionId.Should().NotBe(_mcqId);
            mcq.SourceQuestionId.Should().Be(_mcqId);
            mcq.PublishedVisualOperationId.Should().NotBeNull();
            mcq.TagConfirmed.Should().BeTrue();
            mcq.Options.Should().HaveCount(2).And.ContainSingle(o => o.IsCorrect && o.Content == "3");
            copy.Questions.Single(q => q.OrderIndex == 2).TeacherReferenceJson.Should().Contain("approved");
            (await db.Assignments.SingleAsync(a => a.AssignmentId == _sourceId)).Questions.Should().BeEmpty("the original is untouched");
        }

        _notifications.Verify(n => n.EnqueueAsync(It.IsAny<NotificationOutboxEnqueueCommand>(), It.IsAny<CancellationToken>()), Times.Once);

        // The bank lists the original once, with how many times it was given again; never the copy.
        var bank = await Run(s => s.GetAssignmentBankAsync(null, null));
        var item = bank.Items.Should().ContainSingle().Subject;
        item.AssignmentId.Should().Be(_sourceId);
        item.ReuseCount.Should().Be(1);
        item.QuestionCount.Should().Be(2);
        item.ClassName.Should().Be("Toán 9A");
        var detail = await Run(s => s.GetBankAssignmentDetailAsync(_sourceId));
        detail.Questions.Should().HaveCount(2);
        detail.Questions[0].Options.Should().Contain(o => o.IsCorrect);
        detail.Reuses.Should().ContainSingle(r => r.ClassName == "Toán 9B");

        await FluentActions.Awaiting(() => Run(s => s.ReuseBankAssignmentAsync(reused.AssignmentId, Input(_sessionB))))
            .Should().ThrowAsync<BadRequestException>("a copy is not given again, its original is");
    }

    [Fact]
    public async Task Only_upcoming_sessions_of_own_classes_with_the_same_subject_and_grade_are_accepted()
    {
        await SeedAsync();

        await FluentActions.Awaiting(() => Run(s => s.ReuseBankAssignmentAsync(_sourceId, Input(_sessionGrade8))))
            .Should().ThrowAsync<BadRequestException>().Where(e => e.Message.Contains("cùng khối"));
        await FluentActions.Awaiting(() => Run(s => s.ReuseBankAssignmentAsync(_sourceId, Input(_sessionOther))))
            .Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => Run(s => s.ReuseBankAssignmentAsync(_sourceId,
                new ReuseBankAssignmentInput(_sessionB, DateTime.UtcNow.AddHours(-1), null, null))))
            .Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Removing_from_the_bank_keeps_the_assignment_and_stops_reuse()
    {
        await SeedAsync();
        var token = (await Run(s => s.GetAssignmentBankAsync(null, null))).Items.Single().ConcurrencyToken;

        await Run(s => s.RemoveBankAssignmentAsync(_sourceId, token));

        (await Run(s => s.GetAssignmentBankAsync(null, null))).Items.Should().BeEmpty();
        await using (var db = Db())
        {
            var original = await db.Assignments.SingleAsync(a => a.AssignmentId == _sourceId);
            original.IsDeleted.Should().BeFalse();
            original.IsRemovedFromBank.Should().BeTrue();
        }

        await FluentActions.Awaiting(() => Run(s => s.ReuseBankAssignmentAsync(_sourceId, Input(_sessionB))))
            .Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task A_bank_draft_is_an_import_job_in_review_with_a_copy_of_the_questions_and_tells_nobody()
    {
        await SeedAsync();
        CaptureUploads();
        await using (var seed = Db())
        {
            seed.Subjects.Add(new TuteClass.Domain.Entities.Subjects.Subject { SubjectId = _subjectId, SubjectName = "Toán", NormalizedName = "TOAN", Status = "Active" });
            await seed.SaveChangesAsync();
        }

        var draft = await Run(s => s.CreateBankDraftAsync(_sourceId, new CreateBankDraftInput(_sessionB, "  Kiểm tra lại  ")));
        draft.ClassId.Should().Be(_classB);
        draft.Title.Should().Be("Kiểm tra lại");
        draft.SubjectId.Should().Be(_subjectId);
        draft.GradeId.Should().Be("Grade9");
        draft.QuestionCount.Should().Be(2, "deleted questions are not copied");
        draft.VisualCount.Should().Be(1);

        await using var db = Db();
        var job = await db.ExamImportJobs.SingleAsync(j => j.JobId == draft.JobId);
        job.Source.Should().Be(ExamImportSource.Bank);
        job.Status.Should().Be(ExamImportStatus.ReviewRequired);
        job.TeacherId.Should().Be(_teacherId);
        job.SessionId.Should().Be(_sessionB);
        job.SubjectId.Should().Be(_subjectId);
        job.ResultKey.Should().Be($"imports/{draft.JobId}/result.json");

        var result = System.Text.Json.JsonSerializer.Deserialize<ExamImportParsedResult>(_objects[job.ResultKey!])!;
        result.DurationMinutes.Should().Be(45);
        result.Questions.Should().HaveCount(2);
        var mcq = result.Questions![0];
        mcq.QuestionId.Should().NotBe(_mcqId, "the draft becomes a separate assignment");
        mcq.ResolvedChoices.Should().HaveCount(2).And.ContainSingle(c => c.IsCorrect && c.Content == "3");
        mcq.CurriculumNodeId.Should().NotBeNull();
        mcq.TagConfirmed.Should().BeTrue();
        result.Questions[1].QuestionType.Should().Be("ESSAY");

        (await db.Assignments.CountAsync()).Should().Be(1, "nothing is created or given until the teacher publishes");

        // The editor reads the draft like any import job.
        _storage.Setup(o => o.DownloadAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string key, CancellationToken _) => _objects.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null);
        var review = await Run(s => s.GetReviewAsync(draft.JobId));
        review.ExamName.Should().Be("Kiểm tra lại");
        review.Questions.Should().HaveCount(2);
        review.Questions[0].Choices.Should().HaveCount(2).And.ContainSingle(c => c.IsCorrect && c.Content == "3");
        review.Questions[0].Score.Should().Be(4);
        _notifications.Verify(n => n.EnqueueAsync(It.IsAny<NotificationOutboxEnqueueCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_bank_draft_only_goes_to_own_sessions_of_the_same_subject_and_grade_and_leaves_nothing_when_storage_fails()
    {
        await SeedAsync();
        CaptureUploads();

        await FluentActions.Awaiting(() => Run(s => s.CreateBankDraftAsync(_sourceId, new CreateBankDraftInput(_sessionGrade8, null))))
            .Should().ThrowAsync<BadRequestException>();
        await FluentActions.Awaiting(() => Run(s => s.CreateBankDraftAsync(_sourceId, new CreateBankDraftInput(_sessionOther, null))))
            .Should().ThrowAsync<ForbiddenException>();

        _storage.Setup(o => o.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("storage down"));
        await FluentActions.Awaiting(() => Run(s => s.CreateBankDraftAsync(_sourceId, new CreateBankDraftInput(_sessionB, null))))
            .Should().ThrowAsync<IOException>();
        await using var db = Db();
        (await db.ExamImportJobs.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task The_bank_for_a_class_lists_only_assignments_of_its_subject_and_grade()
    {
        await SeedAsync();
        await using (var db = Db())
        {
            db.Assignments.Add(new Assignment
            {
                AssignmentId = Guid.NewGuid(), ClassId = _classGrade8, SessionId = _sessionGrade8, Title = "Đề lớp 8",
                CreatedByTeacherId = _teacherId, Status = AssignmentStatuses.Closed
            });
            await db.SaveChangesAsync();
        }

        (await Run(s => s.GetAssignmentBankAsync(null, null))).Items.Should().HaveCount(2);
        var grade9 = await Run(s => s.GetAssignmentBankAsync(null, null, forClassId: _classB));
        grade9.Items.Should().ContainSingle().Which.AssignmentId.Should().Be(_sourceId);
        (await Run(s => s.GetAssignmentBankAsync(null, null, forClassId: _classGrade8))).Items
            .Should().ContainSingle().Which.Title.Should().Be("Đề lớp 8");
        await FluentActions.Awaiting(() => Run(s => s.GetAssignmentBankAsync(null, null, forClassId: Guid.NewGuid())))
            .Should().ThrowAsync<NotFoundException>();
    }
}
