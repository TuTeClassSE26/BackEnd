using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Analytics;
using TuteClass.Application.Services.Analytics.Models;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Domain.Entities.Analytics;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Curriculum;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Analytics;

public sealed class StudentAssessmentCommentHashTests
{
    [Fact]
    public async Task GenerateComment_ReusesSavedOutput_WhenHashUnchanged()
    {
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var classEntity = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            SubjectId = subjectId,
            Subject = new Subject { SubjectId = subjectId, SubjectName = "Toán" }
        };

        IReadOnlyList<AssignmentAttempt> emptyAttempts = [];
        var profile = StudentAssessmentCalculator.Compute("Toán", []);
        var hash = StudentAssessmentCalculator.ComputeInputHash(profile.AiInput);
        var saved = new StudentAssessmentComment
        {
            StudentId = studentId,
            SubjectId = subjectId,
            InputHash = hash,
            OutputJson = """{"nhanXetChung":"giữ nguyên"}""",
            GeneratedAt = DateTime.UtcNow.AddDays(-1)
        };

        var classRepo = new Mock<IClassRepository>();
        classRepo.Setup(r => r.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classEntity);
        classRepo.Setup(r => r.GetEnrollmentAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassStudent
            {
                ClassId = classId,
                StudentId = studentId,
                Status = ClassStudentStatus.Active.ToString()
            });

        var userRepo = new Mock<IUserRepository>();
        userRepo.Setup(r => r.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                TeacherProfile = new TeacherProfile { TeacherId = teacherId, UserId = userId }
            });

        var analyticsRepo = new Mock<IAnalyticsRepository>();
        analyticsRepo.Setup(r => r.GetGradedAttemptsForStudentClassAsync(
                studentId, classId, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(emptyAttempts);
        analyticsRepo.Setup(r => r.GetCurriculumNodesByIdsAsync(
                It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, CurriculumNode>());
        analyticsRepo.Setup(r => r.GetAssessmentCommentAsync(studentId, subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(saved);

        var ai = new Mock<IStudentAssessmentCommentAiClient>(MockBehavior.Strict);
        var uow = new Mock<IUnitOfWork>();
        var current = new Mock<ICurrentUser>();
        current.SetupGet(c => c.IsAuthenticated).Returns(true);
        current.SetupGet(c => c.UserId).Returns(userId);

        var service = CreateService(
            classRepo.Object, userRepo.Object, analyticsRepo.Object, uow.Object, current.Object, ai.Object);

        var result = await service.GenerateCommentAsync(classId, studentId);

        Assert.True(result.ReusedExisting);
        Assert.False(result.Generated);
        Assert.Equal(hash, result.InputHash);
        ai.Verify(
            c => c.GenerateCommentAsync(It.IsAny<object>(), It.IsAny<CancellationToken>()),
            Times.Never);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GenerateComment_Force_CallsAiEvenWhenHashUnchanged()
    {
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var classEntity = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            SubjectId = subjectId,
            Subject = new Subject { SubjectId = subjectId, SubjectName = "Toán" }
        };

        IReadOnlyList<AssignmentAttempt> emptyAttempts = [];
        var profile = StudentAssessmentCalculator.Compute("Toán", []);
        var hash = StudentAssessmentCalculator.ComputeInputHash(profile.AiInput);
        var saved = new StudentAssessmentComment
        {
            StudentId = studentId,
            SubjectId = subjectId,
            InputHash = hash,
            OutputJson = """{"nhanXetChung":"cũ"}""",
            GeneratedAt = DateTime.UtcNow.AddDays(-1)
        };

        var classRepo = new Mock<IClassRepository>();
        classRepo.Setup(r => r.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classEntity);
        classRepo.Setup(r => r.GetEnrollmentAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassStudent
            {
                ClassId = classId,
                StudentId = studentId,
                Status = ClassStudentStatus.Active.ToString()
            });

        var userRepo = new Mock<IUserRepository>();
        userRepo.Setup(r => r.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                TeacherProfile = new TeacherProfile { TeacherId = teacherId, UserId = userId }
            });

        var analyticsRepo = new Mock<IAnalyticsRepository>();
        analyticsRepo.Setup(r => r.GetGradedAttemptsForStudentClassAsync(
                studentId, classId, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(emptyAttempts);
        analyticsRepo.Setup(r => r.GetCurriculumNodesByIdsAsync(
                It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, CurriculumNode>());
        analyticsRepo.Setup(r => r.GetAssessmentCommentAsync(studentId, subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(saved);

        var ai = new Mock<IStudentAssessmentCommentAiClient>(MockBehavior.Strict);
        ai.Setup(c => c.GenerateCommentAsync(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new { nhanXetChung = "mới" });

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        var current = new Mock<ICurrentUser>();
        current.SetupGet(c => c.IsAuthenticated).Returns(true);
        current.SetupGet(c => c.UserId).Returns(userId);

        var service = CreateService(
            classRepo.Object, userRepo.Object, analyticsRepo.Object, uow.Object, current.Object, ai.Object);

        var result = await service.GenerateCommentAsync(classId, studentId, force: true);

        Assert.True(result.Generated);
        Assert.False(result.ReusedExisting);
        ai.Verify(
            c => c.GenerateCommentAsync(It.IsAny<object>(), It.IsAny<CancellationToken>()),
            Times.Once);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        Assert.DoesNotContain("cũ", saved.OutputJson, StringComparison.Ordinal);
        Assert.Contains("nhanXetChung", saved.OutputJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetOverview_LegacyPipeline_ComparesSavedInsightsWithTheV2Hash()
    {
        // "Nhận xét" saves V2 insights keyed by the V2 hash. With UsePipelineV2 = false the
        // overview returned the legacy hash, so the "Đã có dữ liệu mới" banner never went away.
        var classId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var classEntity = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId,
            SubjectId = subjectId,
            Subject = new Subject { SubjectId = subjectId, SubjectName = "Toán" }
        };

        var classRepo = new Mock<IClassRepository>();
        classRepo.Setup(r => r.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classEntity);
        classRepo.Setup(r => r.GetEnrollmentAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassStudent
            {
                ClassId = classId,
                StudentId = studentId,
                Status = ClassStudentStatus.Active.ToString()
            });
        var userRepo = new Mock<IUserRepository>();
        userRepo.Setup(r => r.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                TeacherProfile = new TeacherProfile { TeacherId = teacherId, UserId = userId }
            });
        var analyticsRepo = new Mock<IAnalyticsRepository>();
        analyticsRepo.Setup(r => r.GetGradedAttemptsForStudentClassAsync(
                studentId, classId, It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<AssignmentAttempt>());
        analyticsRepo.Setup(r => r.GetCurriculumNodesByIdsAsync(
                It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, CurriculumNode>());

        var loader = new Mock<IAssessmentRawDataLoader>();
        loader.Setup(l => l.LoadAsync(It.IsAny<AssessmentScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AssessmentRawBundle([], [], new Dictionary<Guid, RawCurriculumNode>()));
        var cache = new Mock<IStudentAssessmentInsightCache>();
        var v2 = CreateV2(loader.Object, cache.Object);
        var projector = new AiInputProjector();
        string? v2Hash = null;
        cache.Setup(c => c.TryGetLatestAsync(
                It.IsAny<AssessmentScope>(), AIInsightScope.OVERVIEW, null, It.IsAny<CancellationToken>()))
            .Returns(async (AssessmentScope scope, AIInsightScope _, string? _, CancellationToken ct) =>
            {
                var (analytics, assessment, _) = await v2.EvaluateAsync(scope, ct);
                v2Hash = projector.ComputeCanonicalHash(
                    projector.BuildRequest(assessment, analytics, AIInsightScope.OVERVIEW));
                return new StructuredAIInsightsResult(
                    AIInsightScope.OVERVIEW, null, AIInsightStatus.READY, v2Hash, DateTime.UtcNow,
                    "2.7", "1.0", "3.7", [], null);
            });

        var current = new Mock<ICurrentUser>();
        current.SetupGet(c => c.IsAuthenticated).Returns(true);
        current.SetupGet(c => c.UserId).Returns(userId);
        var service = CreateService(
            classRepo.Object, userRepo.Object, analyticsRepo.Object, Mock.Of<IUnitOfWork>(), current.Object,
            Mock.Of<IStudentAssessmentCommentAiClient>(), v2);

        var overview = await service.GetOverviewAsync(classId, studentId, "2026-08-01", "2026-12-06");

        Assert.NotNull(v2Hash);
        Assert.Equal(v2Hash, overview.AiInputHash);
        Assert.Equal(v2Hash, overview.SavedInsights!.InputHash);
        Assert.NotNull(overview.HighlightInputHash);
    }

    private static StudentAssessmentServiceV2 CreateV2(
        IAssessmentRawDataLoader loader, IStudentAssessmentInsightCache cache) =>
        new(
            new AssessmentDataNormalizer(),
            new StudentAnalyticsCalculator(),
            new StudentAssessmentProcessor(),
            new AiInputProjector(),
            loader,
            Mock.Of<IScopedInsightAiClient>(),
            cache,
            NullLogger<StudentAssessmentServiceV2>.Instance);

    private static StudentAssessmentService CreateService(
        IClassRepository classRepo,
        IUserRepository userRepo,
        IAnalyticsRepository analyticsRepo,
        IUnitOfWork uow,
        ICurrentUser current,
        IStudentAssessmentCommentAiClient ai,
        StudentAssessmentServiceV2? v2 = null)
    {
        v2 ??= CreateV2(Mock.Of<IAssessmentRawDataLoader>(), Mock.Of<IStudentAssessmentInsightCache>());

        return new StudentAssessmentService(
            classRepo,
            userRepo,
            analyticsRepo,
            uow,
            current,
            ai,
            v2,
            new AiInputProjector(),
            Options.Create(new AssessmentPipelineOptions
            {
                UsePipelineV2 = false,
                ShadowCompareV2 = false
            }),
            NullLogger<StudentAssessmentService>.Instance);
    }
}
