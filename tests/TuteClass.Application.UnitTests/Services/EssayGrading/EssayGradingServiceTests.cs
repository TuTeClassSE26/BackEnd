using FluentAssertions;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Users;
using Microsoft.Extensions.Logging;
using Moq;
using System.Text.Json;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.EssayGrading;
using TuteClass.Application.Services.EssayGrading.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;
using Xunit;

using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Application.UnitTests.Services.EssayGrading;

public sealed class EssayGradingServiceTests
{
    private readonly Mock<IAssignmentRepository> _assignmentRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IEssayGradingAiClient> _aiClientMock = new();
    private readonly Mock<ILogger<EssayGradingService>> _loggerMock = new();
    private readonly EssayGradingService _sut;
    private readonly Mock<IAssignmentService> _assignmentServiceMock = new();
    private readonly Mock<ICurrentUser> _currentUserMock = new();
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IClassRepository> _classRepositoryMock = new();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly Mock<IExamImportJobRepository> _examImportJobRepositoryMock = new();
    private readonly Mock<IOutboxRepository> _outboxRepositoryMock = new();
    private readonly Mock<IObjectStorageService> _objectStorageServiceMock = new();

    public EssayGradingServiceTests()
    {
        _aiClientMock.Setup(x => x.GenerateRubricAsync(It.IsAny<GenerateRubricAiRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((GenerateRubricAiRequest req, CancellationToken _) =>
            {
                var targetScore = req.MaxScore > 0 ? req.MaxScore : 10.0m;
                var content = req.QuestionContent ?? string.Empty;
                var is3Steps = content.Contains("tam giác") || content.Contains("vectơ") || content.Contains("mệnh đề") || content.Contains("dương");
                var stepCount = is3Steps ? 3 : 4;
                var stepScore = Math.Round(targetScore / stepCount, 2);
                var lastStepScore = targetScore - (stepScore * (stepCount - 1));

                var checkpoints = new List<SemanticCheckpointAiDto>
                {
                    new SemanticCheckpointAiDto(1, "điều kiện xác định & Sin / Cosin & toạ độ & mệnh đề", "x >= 0", true, 1.0m, stepScore),
                    new SemanticCheckpointAiDto(2, "Biến đổi đại số", "f(x)", true, 1.0m, stepScore)
                };

                if (stepCount == 4)
                {
                    checkpoints.Add(new SemanticCheckpointAiDto(3, "Giải phương trình bậc hai", "x = 1", true, 1.0m, stepScore));
                    checkpoints.Add(new SemanticCheckpointAiDto(4, "kết luận tập nghiệm", "S = {1}", true, 1.0m, lastStepScore));
                }
                else
                {
                    checkpoints.Add(new SemanticCheckpointAiDto(3, "kết luận", "Đáp số", true, 1.0m, lastStepScore));
                }

                return new GenerateRubricAiResponse(
                    QuestionId: null,
                    RawProblem: req.QuestionContent,
                    MatchedChunkId: "chunk-1",
                    SimilarityScore: 0.9m,
                    CoreConcept: "Kiến thức Toán học",
                    FinalAnswer: "Đáp số chuẩn",
                    SolutionMethod: new SolutionMethodAiDto(
                        MethodId: "M01",
                        MethodName: "Phương pháp chuẩn",
                        IsPrimary: true,
                        Checkpoints: checkpoints
                    )
                );
            });

        _aiClientMock.Setup(x => x.EvaluateSingleQuestionAsync(It.IsAny<SingleQuestionGradingRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SingleQuestionGradingRequest req, CancellationToken _) =>
            {
                var isAlternative = !string.IsNullOrWhiteSpace(req.StudentAnswerText) && req.StudentAnswerText.Contains("Vi-ét");
                var isEmpty = string.IsNullOrWhiteSpace(req.StudentAnswerText) || req.StudentAnswerText.Contains("chưa nhập bài làm");
                var score = isEmpty ? 0.0m : req.MaxScore;

                return new SingleQuestionGradingResponse(
                    Status: "COMPLETED",
                    SubmissionId: req.SubmissionId,
                    QuestionId: req.QuestionId,
                    Result: new QuestionGradingEvaluationResult(
                        DetectedMethodName: isAlternative ? "ALTERNATIVE" : "STANDARD",
                        MethodMatchConfidence: 0.95m,
                        MaxPossibleScore: req.MaxScore,
                        SuggestedScore: score,
                        ReviewStatus: "RESOLVED",
                        StepEvaluations: new[]
                        {
                            new StepEvaluationDto(1, "S1", isEmpty ? "failed" : "passed", false, false, isEmpty ? req.MaxScore : 0.0m, isEmpty ? "Chưa thực hiện bước này" : "Thực hiện tốt", "LLM", "x=1", 0.95m, isEmpty ? 0m : req.MaxScore, req.MaxScore, "standard")
                        },
                        TeacherReviewReasons: isEmpty ? new[] { "Bài làm còn thiếu nhiều bước quan trọng." } : Array.Empty<string>(),
                        Tier1FullyResolved: true,
                        LlmAdjudicationUsed: false,
                        TokenUsage: 100,
                        LatencyMs: 150
                    )
                );
            });

        _aiClientMock.Setup(x => x.OcrStudentAnswerAsync(It.IsAny<StudentOcrAiRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((StudentOcrAiRequest req, CancellationToken _) =>
                new StudentOcrAiResponse(
                    Status: "SUCCESS",
                    RawText: "Bước 1: Giải phương trình 2x - 1 = 0 => x = 1/2",
                    LatexContent: "x = 1/2",
                    Confidence: 0.95m,
                    StudentSteps: new[]
                    {
                        new StudentOcrAiStepDto(1, "Bước 1: Giải phương trình 2x - 1 = 0", "x = 1/2", 0.95m),
                        new StudentOcrAiStepDto(2, "Bước 2: Biến đổi đại số", "2x = 1", 0.95m),
                        new StudentOcrAiStepDto(3, "Bước 3: Kết luận tập nghiệm", "S = {1/2}", 0.95m)
                    }
                ));

        _currentUserMock.SetupGet(x => x.IsAuthenticated).Returns(true);
        _currentUserMock.SetupGet(x => x.UserId).Returns(Guid.NewGuid());
        _userRepositoryMock.Setup(x => x.GetTeacherProfileByUserIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = Guid.Empty });
        _aiClientMock.Setup(x => x.IngestOfficialRubricAsync(It.IsAny<IngestOfficialRubricAiRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _assignmentServiceMock.Setup(x => x.BatchGradeClassWithAiAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, bool _, CancellationToken __) => {
                var jobId = Guid.NewGuid();
                EssayBatchJobTracker.Register(jobId, id, new() { [Guid.NewGuid()] = [Guid.NewGuid()] });
                return new BatchClassAiGradingResultDto(id, 1, 1) { TrackingJobId = jobId };
            });

        _sut = new EssayGradingService(
            _assignmentRepositoryMock.Object,
            _examImportJobRepositoryMock.Object,
            _outboxRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _aiClientMock.Object,
            _objectStorageServiceMock.Object,
            _loggerMock.Object,
            _currentUserMock.Object, _userRepositoryMock.Object, _assignmentServiceMock.Object, _classRepositoryMock.Object);
    }

    // ====================================================================
    //  1. GenerateRubricAsync — Curriculum RAG branch tests
    // ====================================================================

    [Fact]
    public async Task GenerateRubricAsync_EquationBranch_Produces4StepsSummingToMaxScore()
    {
        var input = new GenerateRubricInput(
            QuestionContent: @"Giải phương trình căn bậc hai: \sqrt{2x - 1} = x - 1",
            MaxScore: 10.0m,
            SessionInfo: new SessionInfoDto(
                ClassName: "Lớp 10A1", GradeLevel: "10", Subject: "Toán",
                ChapterTitle: "Chương 3: Hàm số bậc hai và đồ thị",
                LessonTitle: "Bài 2: Phương trình quy về phương trình bậc hai"));

        var result = await _sut.GenerateRubricAsync(input);

        result.Should().NotBeNull();
        result.IsOfficial.Should().BeFalse("AI-generated rubric is always a draft");
        result.Steps.Should().HaveCount(4, "equation branch produces 4 steps");
        result.Steps.Sum(s => s.MaxScore).Should().Be(10.0m, "all step scores must sum to max score");
        result.Steps[0].Description.Should().Contain("điều kiện xác định");
        result.Steps[1].Description.Should().Contain("Biến đổi đại số");
        result.Steps[2].Description.Should().Contain("Giải phương trình bậc hai");
        result.Steps[3].Description.Should().Contain("kết luận tập nghiệm");
    }

    [Fact]
    public async Task GenerateRubricAsync_ScopesRagToSignedInTeacher()
    {
        var teacherId = Guid.NewGuid();
        _userRepositoryMock.Setup(x => x.GetTeacherProfileByUserIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId });
        GenerateRubricAiRequest? sent = null;
        _aiClientMock.Setup(x => x.GenerateRubricAsync(It.IsAny<GenerateRubricAiRequest>(), It.IsAny<CancellationToken>()))
            .Callback<GenerateRubricAiRequest, CancellationToken>((request, _) => sent = request)
            .ThrowsAsync(new OperationCanceledException());

        await FluentActions.Invoking(() => _sut.GenerateRubricAsync(new GenerateRubricInput("Giải phương trình", 1m, null)))
            .Should().ThrowAsync<OperationCanceledException>();

        sent!.OwnerTeacherId.Should().Be(teacherId.ToString());
    }

    [Fact]
    public async Task GenerateRubricAsync_SendsAssignmentTotalAndUnknownGradeAsNull()
    {
        var assignment = SetupEssayAssignment();
        assignment.Questions.Add(new AssignmentQuestion { QuestionId = Guid.NewGuid(), AssignmentId = assignment.AssignmentId,
            QuestionType = "MCQ", Content = "Trắc nghiệm", Score = 10m });
        assignment.Questions.Add(new AssignmentQuestion { QuestionId = Guid.NewGuid(), AssignmentId = assignment.AssignmentId,
            QuestionType = "ESSAY", Content = "Đã xóa", Score = 5m, IsDeleted = true });
        GenerateRubricAiRequest? sent = null;
        _aiClientMock.Setup(x => x.GenerateRubricAsync(It.IsAny<GenerateRubricAiRequest>(), It.IsAny<CancellationToken>()))
            .Callback<GenerateRubricAiRequest, CancellationToken>((request, _) => sent = request)
            .ThrowsAsync(new OperationCanceledException());

        await FluentActions.Invoking(() => _sut.GenerateRubricAsync(new GenerateRubricInput(
                "Giải phương trình", 10m, null, assignment.AssignmentId, assignment.Questions.First().QuestionId)))
            .Should().ThrowAsync<OperationCanceledException>();

        sent!.TotalScore.Should().Be(20m, "deleted questions do not count; MCQ questions do");
        var sessionInfo = JsonSerializer.SerializeToElement(sent.SessionInfo);
        sessionInfo.GetProperty("gradeLevel").ValueKind.Should().Be(JsonValueKind.Null);
        sessionInfo.GetProperty("className").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task GenerateRubricAsync_SendsKnownGradeFromClass()
    {
        var assignment = SetupEssayAssignment();
        assignment.Class = new TuteClass.Domain.Entities.Classes.ClassEntity { GradeLevel = "Grade11", ClassName = "11A" };
        GenerateRubricAiRequest? sent = null;
        _aiClientMock.Setup(x => x.GenerateRubricAsync(It.IsAny<GenerateRubricAiRequest>(), It.IsAny<CancellationToken>()))
            .Callback<GenerateRubricAiRequest, CancellationToken>((request, _) => sent = request)
            .ThrowsAsync(new OperationCanceledException());

        await FluentActions.Invoking(() => _sut.GenerateRubricAsync(new GenerateRubricInput(
                "Giải phương trình", 10m, null, assignment.AssignmentId, assignment.Questions.Single().QuestionId)))
            .Should().ThrowAsync<OperationCanceledException>();

        JsonSerializer.SerializeToElement(sent!.SessionInfo).GetProperty("gradeLevel").GetInt32().Should().Be(11);
    }

    [Fact]
    public async Task ConfirmAndRegradeAsync_TagsIndexedRubricWithConfirmingTeacher()
    {
        var teacherId = Guid.NewGuid();
        _userRepositoryMock.Setup(x => x.GetTeacherProfileByUserIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId });
        var rubricId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var question = new AssignmentQuestion
        {
            QuestionId = Guid.NewGuid(),
            AssignmentId = assignmentId,
            Rubric = $"{{\"rubricId\":\"{rubricId}\",\"isOfficial\":false,\"steps\":[]}}"
        };
        var assignment = new Assignment { AssignmentId = assignmentId, CreatedByTeacherId = teacherId, Questions = [question] };
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByRubricIdAsync(rubricId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        IngestOfficialRubricAiRequest? sent = null;
        _aiClientMock.Setup(x => x.IngestOfficialRubricAsync(It.IsAny<IngestOfficialRubricAiRequest>(), It.IsAny<CancellationToken>()))
            .Callback<IngestOfficialRubricAiRequest, CancellationToken>((request, _) => sent = request)
            .ReturnsAsync(true);

        await _sut.ConfirmAndRegradeAsync(new ConfirmRubricInput(rubricId, ApplyRegrade: false));

        sent!.OwnerTeacherId.Should().Be(teacherId.ToString());
    }

    [Fact]
    public async Task GenerateRubricAsync_GeometryBranch_Produces3StepsSummingToMaxScore()
    {
        var input = new GenerateRubricInput(
            QuestionContent: "Cho tam giác ABC biết a=5, b=7, góc C=60 độ. Tính cạnh c bằng hệ thức lượng.",
            MaxScore: 8.0m,
            SessionInfo: new SessionInfoDto(LessonTitle: "Hệ thức lượng trong tam giác"));

        var result = await _sut.GenerateRubricAsync(input);

        result.Steps.Should().HaveCount(3, "geometry branch produces 3 steps");
        result.Steps.Sum(s => s.MaxScore).Should().Be(8.0m);
        result.Steps[0].Description.Should().Contain("Sin / Cosin");
    }

    [Fact]
    public async Task GenerateRubricAsync_VectorBranch_ProducesCorrectSteps()
    {
        var input = new GenerateRubricInput(
            QuestionContent: "Cho hai vectơ u và v. Tính tích vô hướng và toạ độ.",
            MaxScore: 6.0m,
            SessionInfo: new SessionInfoDto(LessonTitle: "Vectơ trong mặt phẳng Oxy"));

        var result = await _sut.GenerateRubricAsync(input);

        result.Steps.Should().HaveCount(3);
        result.Steps.Sum(s => s.MaxScore).Should().Be(6.0m);
        result.Steps[0].Description.Should().Contain("toạ độ");
    }

    [Fact]
    public async Task GenerateRubricAsync_PropositionBranch_RecognizesSetKeywords()
    {
        var input = new GenerateRubricInput(
            QuestionContent: "Xác định giá trị chân lý của mệnh đề và biểu diễn tập hợp trên trục số.",
            MaxScore: 5.0m,
            SessionInfo: new SessionInfoDto(LessonTitle: "Mệnh đề và tập hợp"));

        var result = await _sut.GenerateRubricAsync(input);

        result.Steps.Should().HaveCount(3);
        result.Steps.Sum(s => s.MaxScore).Should().Be(5.0m);
        result.Steps[0].Description.Should().Contain("mệnh đề");
    }

    [Fact]
    public async Task GenerateRubricAsync_DefaultBranch_UsedForGenericQuestion()
    {
        var input = new GenerateRubricInput(
            QuestionContent: "Chứng minh rằng biểu thức luôn dương.",
            MaxScore: 4.0m,
            SessionInfo: null);

        var result = await _sut.GenerateRubricAsync(input);

        result.Steps.Should().HaveCount(3, "default branch produces 3 steps");
        result.Steps.Sum(s => s.MaxScore).Should().Be(4.0m);
    }

    [Fact]
    public async Task GenerateRubricAsync_WhenMaxScoreZero_DefaultsTo10()
    {
        var input = new GenerateRubricInput("Giải bất phương trình x^2 - 3x > 0", MaxScore: 0m, SessionInfo: null);

        var result = await _sut.GenerateRubricAsync(input);

        result.TotalScore.Should().Be(10.0m, "zero MaxScore should default to 10");
    }

    // ====================================================================
    //  2. SaveRubricAsync
    // ====================================================================

    [Fact]
    public async Task SaveRubricAsync_WhenAssignmentFound_SavesAndReturnsRubric()
    {
        var assignmentId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var question = new AssignmentQuestion { QuestionId = questionId, AssignmentId = assignmentId, QuestionType = "ESSAY" };
        var assignment = new Assignment { AssignmentId = assignmentId, Title = "Đề kiểm tra", Questions = [question] };

        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(assignmentId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);

        var input = new SaveRubricInput(
            RubricId: null,
            AssignmentId: assignmentId,
            QuestionId: questionId,
            IsOfficial: true,
            SessionInfo: new SessionInfoDto(LessonTitle: "Bài kiểm tra"),
            Steps: [new(1, "Bước 1", 5.0m), new(2, "Bước 2", 5.0m)]);

        var result = await _sut.SaveRubricAsync(input);

        result.AssignmentId.Should().Be(assignmentId);
        result.IsOfficial.Should().BeFalse();
        result.TotalScore.Should().Be(10.0m);
        result.Steps.Should().HaveCount(2);
        question.Rubric.Should().NotBeNullOrWhiteSpace("rubric JSON should be serialized to question entity");
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SaveRubricAsync_WhenAssignmentNotFound_ThrowsNotFoundException()
    {
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(It.IsAny<Guid>(), true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Assignment?)null);

        var input = new SaveRubricInput(null, Guid.NewGuid(), null, false, null, [new(1, "X", 5m)]);

        var act = () => _sut.SaveRubricAsync(input);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    // ====================================================================
    //  3. GetRubricAsync
    // ====================================================================

    [Fact]
    public async Task GetRubricAsync_WhenAssignmentHasValidJson_DeserializesCorrectly()
    {
        var assignmentId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var rubric = new RubricDto(Guid.NewGuid(), assignmentId, questionId, true, null,
            [new(1, "Bước 1", 5m)], 5m, DateTime.UtcNow);
        var json = JsonSerializer.Serialize(rubric, JsonOpts);

        var question = new AssignmentQuestion { QuestionId = questionId, AssignmentId = assignmentId, Rubric = json };
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(assignmentId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Assignment { AssignmentId = assignmentId, Questions = [question] });

        var result = await _sut.GetRubricAsync(assignmentId, questionId);

        result.Should().NotBeNull();
        result!.IsOfficial.Should().BeTrue();
    }

    [Fact]
    public async Task GetRubricAsync_WhenNoRubricJson_ReturnsNull()
    {
        var id = Guid.NewGuid();
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(id, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Assignment { AssignmentId = id });

        var result = await _sut.GetRubricAsync(id);
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetRubricAsync_WhenInvalidJson_ThrowsServiceUnavailable()
    {
        var id = Guid.NewGuid();
        var qId = Guid.NewGuid();
        var question = new AssignmentQuestion { QuestionId = qId, Rubric = "{{invalid json}}" };
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(id, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Assignment { AssignmentId = id, Questions = [question] });

        var act = () => _sut.GetRubricAsync(id, qId);
        await act.Should().ThrowAsync<ServiceUnavailableException>();
    }

    // ====================================================================
    //  4. ConfirmAndRegradeAsync
    // ====================================================================

    [Fact]
    public async Task ConfirmAndRegradeAsync_ShouldLockRubricAsOfficial_AndStartBatchJob()
    {
        var rubricId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var question = new AssignmentQuestion
        {
            QuestionId = questionId,
            AssignmentId = assignmentId,
            Rubric = $"{{\"rubricId\":\"{rubricId}\",\"assignmentId\":\"{assignmentId}\",\"questionId\":\"{questionId}\",\"isOfficial\":false,\"steps\":[]}}"
        };
        var assignment = new Assignment
        {
            AssignmentId = assignmentId,
            Title = "Kiểm tra 15 phút",
            Status = "Published",
            Questions = [question]
        };

        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByRubricIdAsync(rubricId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(assignmentId, It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _assignmentRepositoryMock.Setup(r => r.GetSubmissionsByAssignmentAsync(assignmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _assignmentRepositoryMock.Setup(r => r.GetAttemptsByAssignmentAsync(assignmentId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await _sut.ConfirmAndRegradeAsync(new ConfirmRubricInput(rubricId, ApplyRegrade: true));

        result.IsOfficial.Should().BeTrue();
        result.RegradeTriggered.Should().BeTrue();
        result.BatchJobId.Should().NotBeNull();
        result.Message.Should().Contain("chấm lại");
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }

    [Theory]
    [InlineData(null, "Tổng hợp", null)]
    [InlineData("Chương 2: Điện học", "Chương 2: Điện học", "Định luật Ôm")]
    public async Task ConfirmAndRegradeAsync_IndexesOfficialRubricUnderClassSubjectGradeAndChapter(
        string? chapterTitle, string expectedTopic, string? lessonTitle)
    {
        var rubricId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var sessionInfo = chapterTitle is null ? "null" : $"{{\"chapterTitle\":\"{chapterTitle}\",\"lessonTitle\":\"{lessonTitle}\"}}";
        var question = new AssignmentQuestion
        {
            QuestionId = questionId,
            AssignmentId = assignmentId,
            Content = "Tính cường độ dòng điện",
            Rubric = $"{{\"rubricId\":\"{rubricId}\",\"isOfficial\":false,\"sessionInfo\":{sessionInfo},\"steps\":[]}}"
        };
        var assignment = new Assignment
        {
            AssignmentId = assignmentId,
            Questions = [question],
            Class = new TuteClass.Domain.Entities.Classes.ClassEntity
            {
                GradeLevel = "Grade9",
                Subject = new TuteClass.Domain.Entities.Subjects.Subject { SubjectName = "Vật lý" }
            }
        };
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByRubricIdAsync(rubricId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        IngestOfficialRubricAiRequest? sent = null;
        _aiClientMock.Setup(x => x.IngestOfficialRubricAsync(It.IsAny<IngestOfficialRubricAiRequest>(), It.IsAny<CancellationToken>()))
            .Callback<IngestOfficialRubricAiRequest, CancellationToken>((request, _) => sent = request)
            .ReturnsAsync(true);

        await _sut.ConfirmAndRegradeAsync(new ConfirmRubricInput(rubricId, ApplyRegrade: false));

        sent.Should().NotBeNull();
        sent!.Subject.Should().Be("Vật lý");
        sent.Grade.Should().Be(9);
        sent.Topic.Should().Be(expectedTopic);
        sent.SubTopic.Should().Be(lessonTitle);
    }

    [Fact]
    public async Task ConfirmAndRegradeAsync_WhenNoRegrade_DoesNotStartBatchJob()
    {
        var rubricId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var question = new AssignmentQuestion
        {
            QuestionId = questionId,
            AssignmentId = assignmentId,
            Rubric = $"{{\"rubricId\":\"{rubricId}\",\"assignmentId\":\"{assignmentId}\",\"questionId\":\"{questionId}\",\"isOfficial\":false,\"steps\":[]}}"
        };
        var assignment = new Assignment
        {
            AssignmentId = assignmentId,
            Questions = [question]
        };

        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByRubricIdAsync(rubricId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);

        var result = await _sut.ConfirmAndRegradeAsync(new ConfirmRubricInput(rubricId, ApplyRegrade: false));

        result.IsOfficial.Should().BeTrue();
        result.RegradeTriggered.Should().BeFalse();
        result.BatchJobId.Should().BeNull();
        result.Message.Should().Contain("thành công");
    }

    // ====================================================================
    //  5. ProcessOcrAsync
    // ====================================================================

    [Fact]
    public async Task ProcessOcrAsync_ShouldExtractFormattedFormulasAndSteps()
    {
        var input = new OcrProcessInput(ImageUrl: "https://s3.aws.com/submissions/student1.jpg");

        var result = await _sut.ProcessOcrAsync(input);

        result.Should().NotBeNull();
        result.Confidence.Should().BeGreaterThan(0.9m);
        result.StudentSteps.Should().HaveCountGreaterOrEqualTo(3);
        result.StudentSteps[0].StepNumber.Should().Be(1);
        result.ExtractedText.Should().Contain("Bước");
        result.ExtractedText.Should().Contain("phương trình");
    }

    [Fact]
    public async Task ProcessOcrAsync_NullInput_ThrowsArgumentNull()
    {
        var act = () => _sut.ProcessOcrAsync(null!);
        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task EvaluateSingleQuestion_OcrFailureStopsGrading()
    {
        _aiClientMock.Setup(x => x.OcrStudentAnswerAsync(It.IsAny<StudentOcrAiRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ServiceUnavailableException("OCR failed"));
        await Assert.ThrowsAsync<ServiceUnavailableException>(() => _sut.EvaluateSingleQuestionAsync(
            new EvaluateSingleQuestionInput(null, null, "Problem", ImageUrl: "https://example.com/answer.png")));
        _aiClientMock.Verify(x => x.EvaluateSingleQuestionAsync(It.IsAny<SingleQuestionGradingRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ====================================================================
    //  6. EvaluateSingleQuestionAsync — Core grading flow
    // ====================================================================

    [Fact]
    public async Task EvaluateSingleQuestionAsync_WhenNoOfficialRubric_ShouldEmitFallbackWarningBanner()
    {
        var input = new EvaluateSingleQuestionInput(
            AssignmentId: Guid.NewGuid(),
            QuestionId: Guid.NewGuid(),
            QuestionContent: "Giải phương trình 2x - 1 = 0",
            StudentAnswerText: "Ta có 2x = 1 suy ra x = 1/2. Vậy nghiệm phương trình là x = 1/2.",
            SessionInfo: new SessionInfoDto(LessonTitle: "Phương trình bậc nhất"));

        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Assignment?)null);

        var result = await _sut.EvaluateSingleQuestionAsync(input);

        result.HasOfficialRubric.Should().BeFalse();
        result.Warning.Should().NotBeNullOrEmpty();
        result.Warning.Should().Contain("Chưa có Barem chính thức");
        result.Warning.Should().Contain("Phương trình bậc nhất");
        result.Score.Should().BeGreaterThan(0, "student has a valid answer");
        result.StepResults.Should().NotBeEmpty();
    }

    [Theory]
    [InlineData(0.5, 9.5)]
    [InlineData(12, 0)]
    public async Task EvaluateSingleQuestionAsync_RecalculatesFromDeductions(double deduction, double expected)
    {
        var rubric = new RubricDto(Guid.NewGuid(), Guid.Empty, null, true, null,
            [new(1, "First step", 5m), new(2, "Consequence", 5m)], 10m, DateTime.UtcNow);
        _aiClientMock.Setup(x => x.EvaluateSingleQuestionAsync(It.IsAny<SingleQuestionGradingRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SingleQuestionGradingResponse("COMPLETED", "submission", "question",
                new QuestionGradingEvaluationResult(null, null, 100m, 8m, "RESOLVED",
                    [new(1, null, "failed", true, false, (decimal)deduction, null, null, null, null),
                     new(2, null, "failed", false, true, 0m, null, null, null, null, 5m, 5m)],
                    [], null, null, null, null)));
        var result = await _sut.EvaluateSingleQuestionAsync(new EvaluateSingleQuestionInput(
            null, null, "Calculate x", "x = 1", Rubric: rubric));
        result.Score.Should().Be((decimal)expected);
        result.StepResults[1].AwardedScore.Should().Be(5m);
        result.StepResults[1].ConsequentialError.Should().BeTrue();
    }

    [Theory]
    [InlineData(true, "STANDARD")]
    [InlineData(false, "ALTERNATIVE")]
    public async Task EvaluateSingleQuestionAsync_PreservesAiReviewAndUsesExplicitAlternativeFlag(bool alternative, string methodName)
    {
        _aiClientMock.Setup(x => x.EvaluateSingleQuestionAsync(It.IsAny<SingleQuestionGradingRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SingleQuestionGradingResponse("success", "submission", "question",
                new QuestionGradingEvaluationResult(methodName, 1m, 10m, 6.68m,
                    "MEDIUM_RISK_REVIEW_RECOMMENDED",
                    [new(5, "checkpoint_5", "LOGIC_ERROR", true, false, 1.67m, "Sai m?t", "LLM_ADJUDICATOR", "7,0", 1m, 0m, 1.67m, "M01", "X?c ??nh m?t"),
                     new(6, "checkpoint_6", "SKIPPED", false, false, 1.65m, "Thi?u k?t lu?n", null, null, 1m, 0m, 1.65m)],
                    ["C?n gi?o vi?n ki?m tra"], false, true, 0, 0,
                    DetectedAlternativeMethod: alternative, ReferenceId: "M01", ReferenceVersion: 1,
                    OverallFeedback: "Nh?n x?t t?ng th? t? AI", IsAutoGeneratedRubric: true,
                    WarningMessage: "Barem t?m th?i")));
        var rubric = new RubricDto(Guid.NewGuid(), Guid.Empty, null, true, null,
            [new(1, "Step", 10m)], 10m, DateTime.UtcNow);
        var result = await _sut.EvaluateSingleQuestionAsync(new EvaluateSingleQuestionInput(
            null, null, "Calculate x", "x = 1", Rubric: rubric));
        result.Score.Should().Be(6.68m);
        result.DetectedAlternativeMethod.Should().Be(alternative);
        result.GeneralFeedback.Should().Be("Nh?n x?t t?ng th? t? AI");
        result.Warning.Should().Be("Barem t?m th?i");
        result.HasOfficialRubric.Should().BeFalse();
        result.ReviewStatus.Should().Be("MEDIUM_RISK_REVIEW_RECOMMENDED");
        result.TeacherReviewReasons.Should().Contain("C?n gi?o vi?n ki?m tra");
        result.ReferenceId.Should().Be("M01");
        result.StepResults[0].Evidence.Should().Be("7,0");
        result.StepResults[0].VerifierType.Should().Be("LLM_ADJUDICATOR");
    }

    [Fact]
    public async Task EvaluateSingleQuestionAsync_WhenOfficialRubricProvided_NoWarning()
    {
        var rubric = new RubricDto(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), true, null,
            [new(1, "Thiết lập phương trình x = giá trị cụ thể", 5.0m), new(2, "Kết luận nghiệm phương trình", 5.0m)],
            10.0m, DateTime.UtcNow);

        var input = new EvaluateSingleQuestionInput(
            AssignmentId: rubric.AssignmentId,
            QuestionId: rubric.QuestionId,
            QuestionContent: "Giải phương trình x + 3 = 7",
            StudentAnswerText: "x + 3 = 7, suy ra x = 4. Vậy nghiệm phương trình x = 4.",
            Rubric: rubric);

        var result = await _sut.EvaluateSingleQuestionAsync(input);

        result.HasOfficialRubric.Should().BeTrue();
        result.Warning.Should().BeNull();
        result.Score.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task EvaluateSingleQuestionAsync_WhenAlternativeMethodUsed_ShouldDetectAndAwardFullScore()
    {
        var rubric = new RubricDto(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), true, null,
            [new(1, "Phân tích đa thức thành nhân tử", 5.0m), new(2, "Kết luận các nghiệm", 5.0m)],
            10.0m, DateTime.UtcNow);

        var input = new EvaluateSingleQuestionInput(
            AssignmentId: rubric.AssignmentId,
            QuestionId: rubric.QuestionId,
            QuestionContent: "Tìm nghiệm phương trình x^2 - 5x + 6 = 0",
            StudentAnswerText: "Áp dụng định lý Vi-ét: ta có x1 + x2 = 5 và x1 * x2 = 6, nhẩm được hai nghiệm là x1 = 2 và x2 = 3.",
            Rubric: rubric);

        var result = await _sut.EvaluateSingleQuestionAsync(input);

        result.HasOfficialRubric.Should().BeTrue();
        result.Warning.Should().BeNull();
        result.DetectedAlternativeMethod.Should().BeTrue();
        result.Score.Should().Be(10.0m);
        result.StepResults.Should().AllSatisfy(s => s.Status.Should().Be("passed"));
        result.GeneralFeedback.Should().Contain("Cách giải sáng tạo");
    }

    [Fact]
    public async Task EvaluateSingleQuestionAsync_WhenEmptyAnswer_AllStepsFailed()
    {
        var rubric = new RubricDto(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), true, null,
            [new(1, "Bước 1", 3.0m), new(2, "Bước 2", 3.0m), new(3, "Bước 3", 4.0m)],
            10.0m, DateTime.UtcNow);

        var input = new EvaluateSingleQuestionInput(
            AssignmentId: rubric.AssignmentId,
            QuestionId: rubric.QuestionId,
            QuestionContent: "Giải hệ phương trình",
            StudentAnswerText: "",
            Rubric: rubric);

        var result = await _sut.EvaluateSingleQuestionAsync(input);

        result.Score.Should().Be(0m);
        result.StepResults.Should().AllSatisfy(s =>
        {
            s.Status.Should().Be("failed");
            s.AwardedScore.Should().Be(0m);
        });
        result.GeneralFeedback.Should().Contain("thiếu");
    }

    [Fact]
    public async Task EvaluateSingleQuestionAsync_ScoreClampedToMax()
    {
        // Edge case: ensure total never exceeds maxPossible even with rounding
        var rubric = new RubricDto(
            Guid.NewGuid(), Guid.Empty, null, true, null,
            [new(1, "Bước kiểm tra công thức phương trình", 0.3m)],
            0.3m, DateTime.UtcNow);

        var input = new EvaluateSingleQuestionInput(
            null, null, "Tính x = 1",
            "x = 1 theo phương trình, giải bằng cách thay số ta được kết quả đúng",
            Rubric: rubric);

        var result = await _sut.EvaluateSingleQuestionAsync(input);

        result.Score.Should().BeLessThanOrEqualTo(rubric.TotalScore);
    }

    // ====================================================================
    //  7. SubmitStudentAnswerAsync
    // ====================================================================

    [Fact]
    public async Task SubmitStudentAnswerAsync_TextOnly_CreatesNewSubmission()
    {
        var assignmentId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(assignmentId, false, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Assignment { AssignmentId = assignmentId });
        _assignmentRepositoryMock.Setup(r => r.GetSubmissionByAssignmentAndStudentAsync(assignmentId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((AssignmentSubmission?)null);
        _assignmentRepositoryMock.Setup(r => r.GetActiveAttemptAsync(assignmentId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((AssignmentAttempt?)null);

        var input = new StudentSubmissionInput(studentId, assignmentId, AnswerText: "x = 5 là nghiệm.");

        var result = await _sut.SubmitStudentAnswerAsync(input);

        result.Status.Should().Be("Submitted");
        result.ExtractedText.Should().Be("x = 5 là nghiệm.");
        result.ExtractedSteps.Should().BeEmpty("no image submitted so no OCR");
        _assignmentRepositoryMock.Verify(r => r.AddSubmissionAsync(It.IsAny<AssignmentSubmission>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SubmitStudentAnswerAsync_WithImage_RunsOcrAndIncludesSteps()
    {
        var assignmentId = Guid.NewGuid();
        var studentId = Guid.NewGuid();

        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(assignmentId, false, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Assignment { AssignmentId = assignmentId });
        _assignmentRepositoryMock.Setup(r => r.GetSubmissionByAssignmentAndStudentAsync(assignmentId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((AssignmentSubmission?)null);
        _assignmentRepositoryMock.Setup(r => r.GetActiveAttemptAsync(assignmentId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((AssignmentAttempt?)null);

        var input = new StudentSubmissionInput(studentId, assignmentId, ImageUrl: "https://s3.com/photo.jpg", FileName: "photo.jpg");

        var result = await _sut.SubmitStudentAnswerAsync(input);

        result.ExtractedSteps.Should().NotBeEmpty("OCR should extract math steps from image");
        result.ExtractedText.Should().Contain("Bước");
    }

    [Fact]
    public async Task SubmitStudentAnswerAsync_UpdatesExistingSubmission()
    {
        var assignmentId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var existing = new AssignmentSubmission
        {
            SubmissionId = Guid.NewGuid(), AssignmentId = assignmentId, StudentId = studentId,
            Content = "old", Status = "Draft"
        };

        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(assignmentId, false, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Assignment { AssignmentId = assignmentId });
        _assignmentRepositoryMock.Setup(r => r.GetSubmissionByAssignmentAndStudentAsync(assignmentId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);
        _assignmentRepositoryMock.Setup(r => r.GetActiveAttemptAsync(assignmentId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((AssignmentAttempt?)null);

        var input = new StudentSubmissionInput(studentId, assignmentId, AnswerText: "new updated answer");

        var result = await _sut.SubmitStudentAnswerAsync(input);

        result.SubmissionId.Should().Be(existing.SubmissionId);
        existing.Content.Should().Be("new updated answer");
        existing.Status.Should().Be("Submitted");
        _assignmentRepositoryMock.Verify(r => r.UpdateSubmission(existing), Times.Once);
    }

    [Fact]
    public async Task SubmitStudentAnswerAsync_WhenAssignmentNotFound_ThrowsKeyNotFound()
    {
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(It.IsAny<Guid>(), false, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Assignment?)null);

        var act = () => _sut.SubmitStudentAnswerAsync(
            new StudentSubmissionInput(Guid.NewGuid(), Guid.NewGuid(), AnswerText: "x = 1"));

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    // ====================================================================
    //  8. StartBatchGradeJobAsync
    // ====================================================================

    [Fact]
    public async Task StartBatchGradeJobAsync_CreatesJobAndReturnsProcessingStatus()
    {
        var assignmentId = Guid.NewGuid();
        var essayQuestion = new AssignmentQuestion { QuestionId = Guid.NewGuid(), QuestionType = "ESSAY", Score = 10 };
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(assignmentId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Assignment { AssignmentId = assignmentId, Questions = [essayQuestion] });
        _assignmentRepositoryMock.Setup(r => r.GetAttemptsByAssignmentIdAsync(assignmentId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new AssignmentAttempt { AttemptId = Guid.NewGuid(), Status = AttemptStatuses.Submitted }]);

        var result = await _sut.StartBatchGradeJobAsync(new StartBatchGradeJobInput(assignmentId));

        result.JobId.Should().NotBeEmpty();
        result.Status.Should().Be("PROCESSING");
        result.TotalCount.Should().Be(1);
        result.CompletedCount.Should().Be(0);
        result.AssignmentId.Should().Be(assignmentId);
    }

    [Fact]
    public async Task StartBatchGradeJobAsync_WhenAssignmentNotFound_ThrowsNotFound()
    {
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(It.IsAny<Guid>(), true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Assignment?)null);

        _assignmentServiceMock.Setup(x => x.BatchGradeClassWithAiAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())).ThrowsAsync(new NotFoundException("Missing"));
        var act = () => _sut.StartBatchGradeJobAsync(new StartBatchGradeJobInput(Guid.NewGuid()));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    // ====================================================================
    //  9. GetBatchJobStatusAsync
    // ====================================================================

    [Fact]
    public async Task GetBatchJobStatusAsync_WhenJobDoesNotExist_ReturnsNull()
    {
        var result = await _sut.GetBatchJobStatusAsync(Guid.NewGuid());
        result.Should().BeNull();
    }

    // ====================================================================
    // 10. PublishGradesAsync
    // ====================================================================

    [Fact]
    public async Task PublishGradesAsync_UpdatesSubmissionsToPublished()
    {
        var assignmentId = Guid.NewGuid();
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(assignmentId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Assignment { AssignmentId = assignmentId });
        var sub1 = new AssignmentSubmission { SubmissionId = Guid.NewGuid(), Status = "Graded" };
        var sub2 = new AssignmentSubmission { SubmissionId = Guid.NewGuid(), Status = "Graded" };

        _assignmentRepositoryMock.Setup(r => r.GetSubmissionsByAssignmentAsync(assignmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([sub1, sub2]);
        _assignmentRepositoryMock.Setup(r => r.GetAttemptsByAssignmentAsync(assignmentId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await _sut.PublishGradesAsync(new PublishGradesInput(assignmentId));

        result.PublishedCount.Should().Be(2);
        result.AssignmentId.Should().Be(assignmentId);
        sub1.Status.Should().Be("PUBLISHED");
        sub2.Status.Should().Be("PUBLISHED");
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private Assignment SetupEssayAssignment(RubricDto? rubric = null)
    {
        var assignment = new Assignment { AssignmentId = Guid.NewGuid() };
        assignment.Questions.Add(new AssignmentQuestion { QuestionId = Guid.NewGuid(), AssignmentId = assignment.AssignmentId,
            QuestionType = "ESSAY", Content = "Question", Score = 10m,
            Rubric = rubric is null ? null : JsonSerializer.Serialize(rubric, JsonOpts) });
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(assignment.AssignmentId, true, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        return assignment;
    }

    [Fact]
    public async Task SaveRubric_UnknownQuestion_DoesNotReturnPhantomPersistence()
    {
        var assignment = SetupEssayAssignment();
        await FluentActions.Invoking(() => _sut.SaveRubricAsync(new(null, assignment.AssignmentId, Guid.NewGuid(), false, null, [new(1, "Step", 10m)])))
            .Should().ThrowAsync<BadRequestException>();
        assignment.Questions.Single().Rubric.Should().BeNull();
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveRubric_UnknownUpdateId_DoesNotReplaceExistingRubric()
    {
        var assignment = SetupEssayAssignment();
        var question = assignment.Questions.Single();
        var created = await _sut.SaveRubricAsync(new(null, assignment.AssignmentId, question.QuestionId, false, null, [new(1, "Step", 10m)]));
        var snapshot = question.Rubric;
        await FluentActions.Invoking(() => _sut.SaveRubricAsync(new(Guid.NewGuid(), assignment.AssignmentId, question.QuestionId, false, null, [new(1, "Changed", 10m)])))
            .Should().ThrowAsync<NotFoundException>();
        question.Rubric.Should().Be(snapshot);
    }

    [Fact]
    public async Task SaveRubric_MethodsWithoutIds_GetStableIdsAndExactlyOnePrimary()
    {
        var assignment = SetupEssayAssignment();
        var question = assignment.Questions.Single();
        RubricMethodDto[] methods =
        [
            new(null, "Cách 1", false, [new(1, "A", 10m)]),
            new("", "Cách 2", false, [new(1, "B", 10m)]),
            new("M01", "Cách 3", true, [new(1, "C", 10m)]),
        ];

        var saved = await _sut.SaveRubricAsync(new(null, assignment.AssignmentId, question.QuestionId, false, null,
            [new(1, "A", 10m)], Methods: methods));

        saved.Methods!.Select(m => m.MethodId).Should().OnlyHaveUniqueItems().And.OnlyContain(id => !string.IsNullOrWhiteSpace(id));
        saved.Methods!.Count(m => m.IsPrimary).Should().Be(1);
        saved.Methods!.Single(m => m.IsPrimary).MethodName.Should().Be("Cách 3");
    }

    [Fact]
    public async Task SaveRubric_RetainsAnswerSourceAndMethodName()
    {
        var assignment = SetupEssayAssignment();
        var question = assignment.Questions.Single();

        var saved = await _sut.SaveRubricAsync(new(null, assignment.AssignmentId, question.QuestionId, false, null,
            [new(1, "Step", 10m)], FinalAnswer: "x = 1", FinalAnswerSource: "teacher", SolutionMethodName: "Phân tích"));

        saved.FinalAnswerSource.Should().Be("TEACHER");
        saved.SolutionMethodName.Should().Be("Phân tích");
        var reread = await _sut.GetRubricAsync(assignment.AssignmentId, question.QuestionId);
        reread!.FinalAnswerSource.Should().Be("TEACHER");
    }

    [Fact]
    public async Task GenerateRubric_KeepsOptionalStepFlagFromAi()
    {
        _aiClientMock.Setup(x => x.GenerateRubricAsync(It.IsAny<GenerateRubricAiRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GenerateRubricAiResponse(null, null, null, null, "c", "$x = 1$",
                new SolutionMethodAiDto("M01", "Chuẩn", true,
                [
                    new SemanticCheckpointAiDto(1, "Điều kiện", "$x \\ge 0$", IsMandatory: false),
                    new SemanticCheckpointAiDto(2, "Giải", "$x = 1$"),
                ])));

        var result = await _sut.GenerateRubricAsync(new GenerateRubricInput("Giải $\\sqrt{x} = 1$", 1m, null));

        result.Steps.Select(s => s.IsMandatory).Should().Equal(false, true);
        result.Methods!.Single().Steps.Select(s => s.IsMandatory).Should().Equal(false, true);
    }

    [Fact]
    public async Task SaveRubric_OptionalStepFlag_IsPersisted()
    {
        var assignment = SetupEssayAssignment();
        var question = assignment.Questions.Single();

        await _sut.SaveRubricAsync(new(null, assignment.AssignmentId, question.QuestionId, false, null,
            [new(1, "Điều kiện", 2m, IsMandatory: false), new(2, "Giải", 8m)]));

        var reread = await _sut.GetRubricAsync(assignment.AssignmentId, question.QuestionId);
        reread!.Steps.Select(s => s.IsMandatory).Should().Equal(false, true);
    }

    [Fact]
    public async Task SaveRubric_CommonPitfalls_AreCleanedAndPersisted()
    {
        var assignment = SetupEssayAssignment();
        var question = assignment.Questions.Single();
        string[] pitfalls = ["  Quên đổi chiều bất đẳng thức  ", "", "   ", "Quên ĐKXĐ", "c", "d", "e", "f"];

        var saved = await _sut.SaveRubricAsync(new(null, assignment.AssignmentId, question.QuestionId, false, null,
            [new(1, "Step", 10m)], CommonPitfalls: pitfalls));

        saved.CommonPitfalls.Should().Equal("Quên đổi chiều bất đẳng thức", "Quên ĐKXĐ", "c", "d", "e");
        var reread = await _sut.GetRubricAsync(assignment.AssignmentId, question.QuestionId);
        reread!.CommonPitfalls.Should().Equal(saved.CommonPitfalls);
    }

    [Fact]
    public async Task GenerateRubric_PassesReviewWarningsAndCapsPitfalls()
    {
        _aiClientMock.Setup(x => x.GenerateRubricAsync(It.IsAny<GenerateRubricAiRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GenerateRubricAiResponse(null, null, null, null, "c", "$5$",
                new SolutionMethodAiDto("M01", "Chuẩn", true, [new SemanticCheckpointAiDto(1, "Kết quả", "$5$")]),
                CommonPitfalls: ["a", "b", "c", "d", "e", "f"],
                ReviewWarnings: ["Sai số học trong độ dài vectơ", "  "]));

        var result = await _sut.GenerateRubricAsync(new GenerateRubricInput("Tính", 1m, null));

        result.CommonPitfalls.Should().Equal("a", "b", "c", "d", "e");
        result.ReviewWarnings.Should().Equal("Sai số học trong độ dài vectơ");
    }

    [Fact]
    public async Task EvaluateSingle_UsesQuestionScoreAndSendsEveryRubricMethod()
    {
        var methods = new List<RubricMethodDto>
        {
            new("M01", "Chuẩn", true, [new(1, "Bước chuẩn", 4m)]),
            new("M02", "Vi-ét", false, [new(1, "Bước Vi-ét", 4m)])
        };
        var assignment = SetupEssayAssignment(new RubricDto(Guid.NewGuid(), Guid.Empty, null, true, null,
            [new(1, "Bước chuẩn", 4m)], 4m, DateTime.UtcNow, Methods: methods));
        var question = assignment.Questions.Single();
        SingleQuestionGradingRequest? sent = null;
        _aiClientMock.Setup(x => x.EvaluateSingleQuestionAsync(It.IsAny<SingleQuestionGradingRequest>(), It.IsAny<CancellationToken>()))
            .Callback<SingleQuestionGradingRequest, CancellationToken>((r, _) => sent = r)
            .ThrowsAsync(new InvalidOperationException("stop"));

        await FluentActions.Invoking(() => _sut.EvaluateSingleQuestionAsync(
                new EvaluateSingleQuestionInput(assignment.AssignmentId, question.QuestionId, "Q", StudentAnswerText: "x")))
            .Should().ThrowAsync<Exception>();

        sent.Should().NotBeNull();
        sent!.MaxScore.Should().Be(10m, "the question is worth 10 even though the old rubric totals 4");
        var reference = JsonSerializer.Serialize(sent.ReferenceMethod,
            new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        reference.Should().Contain("alternative_methods").And.Contain("Bước Vi-ét\",\"max_score\":10",
            "the alternative method is rescaled to the question score too");
    }

    [Fact]
    public async Task EvaluateSingle_WithoutRubric_StoresTheGeneratedDraftOnce()
    {
        var assignment = SetupEssayAssignment();
        var question = assignment.Questions.Single();
        var input = new EvaluateSingleQuestionInput(assignment.AssignmentId, question.QuestionId, "Q", StudentAnswerText: "x");

        await _sut.EvaluateSingleQuestionAsync(input);
        question.Rubric.Should().NotBeNull();
        var stored = JsonSerializer.Deserialize<RubricDto>(question.Rubric!, JsonOpts)!;
        stored.IsOfficial.Should().BeFalse();

        await _sut.EvaluateSingleQuestionAsync(input);
        _aiClientMock.Verify(x => x.GenerateRubricAsync(It.IsAny<GenerateRubricAiRequest>(), It.IsAny<CancellationToken>()), Times.Once);
        JsonSerializer.Deserialize<RubricDto>(question.Rubric!, JsonOpts)!.RubricId.Should().Be(stored.RubricId);
    }

    [Fact]
    public async Task ConfirmAndRegrade_RegradeFailure_StillReportsConfirmedRubric()
    {
        var rubric = new RubricDto(Guid.NewGuid(), Guid.Empty, null, false, null, [new(1, "Step", 10m)], 10m, DateTime.UtcNow);
        var assignment = SetupEssayAssignment(rubric);
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByRubricIdAsync(rubric.RubricId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _assignmentServiceMock.Setup(x => x.BatchGradeClassWithAiAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConflictException("Đang có đợt chấm khác chạy.", "BATCH_GRADING_IN_PROGRESS"));

        var result = await _sut.ConfirmAndRegradeAsync(new ConfirmRubricInput(rubric.RubricId, ApplyRegrade: true));

        result.IsOfficial.Should().BeTrue();
        result.RegradeTriggered.Should().BeFalse();
        result.BatchJobId.Should().BeNull();
        result.Message.Should().Contain("Đang có đợt chấm khác chạy");
        JsonSerializer.Deserialize<RubricDto>(assignment.Questions.Single().Rubric!, JsonOpts)!.IsOfficial.Should().BeTrue();
    }

    [Fact]
    public async Task ConfirmAndRegrade_DeletedQuestionRubric_IsNotConfirmed()
    {
        var rubric = new RubricDto(Guid.NewGuid(), Guid.Empty, null, false, null, [new(1, "Step", 10m)], 10m, DateTime.UtcNow);
        var assignment = SetupEssayAssignment(rubric);
        assignment.Questions.Single().IsDeleted = true;
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByRubricIdAsync(rubric.RubricId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);

        await FluentActions.Invoking(() => _sut.ConfirmAndRegradeAsync(new ConfirmRubricInput(rubric.RubricId, ApplyRegrade: false)))
            .Should().ThrowAsync<InvalidOperationException>();
        _aiClientMock.Verify(x => x.IngestOfficialRubricAsync(It.IsAny<IngestOfficialRubricAiRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveRubric_UnchangedOfficialStaysOfficial_ChangedBecomesDraft()
    {
        var assignment = SetupEssayAssignment();
        var question = assignment.Questions.Single();
        var saved = await _sut.SaveRubricAsync(new(null, assignment.AssignmentId, question.QuestionId, false, null,
            [new(1, "Step", 10m)], FinalAnswer: "x = 1"));
        question.Rubric = JsonSerializer.Serialize(saved with { IsOfficial = true }, JsonOpts);

        var same = await _sut.SaveRubricAsync(new(saved.RubricId, assignment.AssignmentId, question.QuestionId, false, null,
            [new(1, "Step", 10m)], FinalAnswer: "x = 1"));
        same.IsOfficial.Should().BeTrue("re-saving the confirmed rubric unchanged must not demote it");

        var edited = await _sut.SaveRubricAsync(new(saved.RubricId, assignment.AssignmentId, question.QuestionId, true, null,
            [new(1, "Step changed", 10m)], FinalAnswer: "x = 1"));
        edited.IsOfficial.Should().BeFalse("a changed rubric is a draft until it is confirmed again");
    }

    [Fact]
    public async Task SaveRubric_ReviewWarnings_StayUntilSentAgainOrConfirmed()
    {
        var assignment = SetupEssayAssignment();
        var question = assignment.Questions.Single();

        var saved = await _sut.SaveRubricAsync(new(null, assignment.AssignmentId, question.QuestionId, false, null,
            [new(1, "Step", 10m)], ReviewWarnings: ["Đáp án lệch bước cuối"]));
        saved.ReviewWarnings.Should().Equal("Đáp án lệch bước cuối");

        // A save that does not send them (older client) keeps the stored ones.
        var kept = await _sut.SaveRubricAsync(new(saved.RubricId, assignment.AssignmentId, question.QuestionId, false, null,
            [new(1, "Step sửa", 10m)]));
        kept.ReviewWarnings.Should().Equal("Đáp án lệch bước cuối");

        // An editor that sends an empty list (e.g. after regenerating a clean draft) clears them.
        var cleared = await _sut.SaveRubricAsync(new(saved.RubricId, assignment.AssignmentId, question.QuestionId, false, null,
            [new(1, "Step sửa", 10m)], ReviewWarnings: []));
        cleared.ReviewWarnings.Should().BeNull();
    }

    [Fact]
    public async Task ConfirmRubric_DropsReviewWarnings()
    {
        var rubricId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var question = new AssignmentQuestion
        {
            QuestionId = Guid.NewGuid(),
            AssignmentId = assignmentId,
            Content = "Tính",
            Rubric = $"{{\"rubricId\":\"{rubricId}\",\"isOfficial\":false,\"steps\":[{{\"stepNumber\":1,\"description\":\"a\",\"maxScore\":1}}],\"reviewWarnings\":[\"Nghi ngờ\"]}}"
        };
        var assignment = new Assignment { AssignmentId = assignmentId, Questions = [question] };
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByRubricIdAsync(rubricId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _aiClientMock.Setup(x => x.IngestOfficialRubricAsync(It.IsAny<IngestOfficialRubricAiRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await _sut.ConfirmAndRegradeAsync(new ConfirmRubricInput(rubricId, ApplyRegrade: false));

        var stored = JsonSerializer.Deserialize<RubricDto>(question.Rubric!, JsonOpts)!;
        stored.IsOfficial.Should().BeTrue();
        stored.ReviewWarnings.Should().BeNull();
    }

    [Fact]
    public async Task SaveRubric_MethodWithoutSteps_IsRejected()
    {
        var assignment = SetupEssayAssignment();
        var question = assignment.Questions.Single();
        RubricMethodDto[] methods = [new(null, "Trống", false, [])];

        await FluentActions.Invoking(() => _sut.SaveRubricAsync(new(null, assignment.AssignmentId, question.QuestionId, false, null,
                [new(1, "Step", 10m)], Methods: methods)))
            .Should().ThrowAsync<BadRequestException>();
        question.Rubric.Should().BeNull();
    }

    [Fact]
    public async Task SaveRubric_UpdateOfficial_InvalidatesConfirmationAndPreservesId()
    {
        var assignment = SetupEssayAssignment();
        var question = assignment.Questions.Single();
        var id = Guid.NewGuid();
        question.Rubric = JsonSerializer.Serialize(new RubricDto(id, assignment.AssignmentId, question.QuestionId, true, null,
            [new(1, "Old", 10m)], 10m, DateTime.UtcNow), JsonOpts);
        var result = await _sut.SaveRubricAsync(new(id, assignment.AssignmentId, question.QuestionId, true, null, [new(1, "New", 10m)]));
        result.RubricId.Should().Be(id);
        result.IsOfficial.Should().BeFalse();
        (await _sut.GetRubricAsync(assignment.AssignmentId, question.QuestionId))!.Steps.Single().Description.Should().Be("New");
    }

    [Fact]
    public async Task Rubric_GetByIdAndConfirm_WorkForPersistedDraft()
    {
        var assignment = SetupEssayAssignment();
        var question = assignment.Questions.Single();
        var created = await _sut.SaveRubricAsync(new(null, assignment.AssignmentId, question.QuestionId, false, null, [new(1, "Step", 10m)]));
        _assignmentRepositoryMock.Setup(x => x.GetAssignmentByRubricIdAsync(created.RubricId, It.IsAny<CancellationToken>())).ReturnsAsync(assignment);
        (await _sut.GetRubricByIdAsync(created.RubricId))!.RubricId.Should().Be(created.RubricId);
        await _sut.ConfirmAndRegradeAsync(new(created.RubricId, false));
        (await _sut.GetRubricByIdAsync(created.RubricId))!.IsOfficial.Should().BeTrue();
        _aiClientMock.Verify(x => x.IngestOfficialRubricAsync(It.Is<IngestOfficialRubricAiRequest>(r => r.RawProblem == "Question"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Confirm_IngestionFailure_KeepsPersistedDraftUnofficial()
    {
        var assignment = SetupEssayAssignment();
        var question = assignment.Questions.Single();
        var created = await _sut.SaveRubricAsync(new(null, assignment.AssignmentId, question.QuestionId, false, null, [new(1, "Step", 10m)]));
        _assignmentRepositoryMock.Setup(x => x.GetAssignmentByRubricIdAsync(created.RubricId, It.IsAny<CancellationToken>())).ReturnsAsync(assignment);
        _aiClientMock.Setup(x => x.IngestOfficialRubricAsync(It.IsAny<IngestOfficialRubricAiRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        await FluentActions.Invoking(() => _sut.ConfirmAndRegradeAsync(new(created.RubricId, false))).Should().ThrowAsync<ServiceUnavailableException>();
        (await _sut.GetRubricAsync(assignment.AssignmentId, question.QuestionId))!.IsOfficial.Should().BeFalse();
    }

    [Fact]
    public async Task SaveRubric_ForeignTeacher_IsForbidden()
    {
        var assignment = SetupEssayAssignment();
        assignment.CreatedByTeacherId = Guid.NewGuid();
        await FluentActions.Invoking(() => _sut.SaveRubricAsync(new(null, assignment.AssignmentId, assignment.Questions.Single().QuestionId,
            false, null, [new(1, "Step", 10m)]))).Should().ThrowAsync<ForbiddenException>();
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GradeSubmission_WritesOnlyTargetSuggestions_AndKeepsTeacherScore()
    {
        var assignment = SetupEssayAssignment();
        var question = assignment.Questions.Single();
        var answer = new StudentAnswer { QuestionId = question.QuestionId, AnswerText = "Answer", Score = 4m,
            GradingStatus = GradingStatuses.TeacherConfirmed, Feedback = "Teacher" };
        var target = new AssignmentAttempt { Assignment = assignment, AssignmentId = assignment.AssignmentId,
            Status = AttemptStatuses.Graded, Score = 4m, StudentAnswers = [answer] };
        var unrelated = new AssignmentAttempt { AssignmentId = assignment.AssignmentId,
            StudentAnswers = [new StudentAnswer { QuestionId = question.QuestionId, Score = 2m }] };
        _assignmentRepositoryMock.Setup(x => x.GetAttemptByIdAsync(target.AttemptId, true, false, It.IsAny<CancellationToken>())).ReturnsAsync(target);
        _assignmentRepositoryMock.Setup(x => x.GetAttemptsByAssignmentIdAsync(assignment.AssignmentId, true, It.IsAny<CancellationToken>())).ReturnsAsync([unrelated, target]);
        await _sut.GradeSubmissionAsync(new(target.AttemptId));
        answer.AiSuggestedScore.Should().NotBeNull();
        answer.Score.Should().Be(4m);
        answer.GradingStatus.Should().Be(GradingStatuses.TeacherConfirmed);
        target.Score.Should().Be(4m);
        unrelated.StudentAnswers.Single().Score.Should().Be(2m);
        _assignmentRepositoryMock.Verify(x => x.GetAttemptsByAssignmentIdAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PublishGrades_AcceptsSuggestionsAndRecordsConfirmedAttemptsIdempotently()
    {
        var assignment = SetupEssayAssignment();
        var confirmed = new AssignmentAttempt { Status = AttemptStatuses.Graded, Score = 8m,
            StudentAnswers = [new StudentAnswer { QuestionId = assignment.Questions.Single().QuestionId, Score = 8m, GradingStatus = GradingStatuses.TeacherConfirmed }] };
        var suggested = new AssignmentAttempt { Status = AttemptStatuses.Graded, Score = 9m,
            StudentAnswers = [new StudentAnswer { QuestionId = assignment.Questions.Single().QuestionId, Score = 9m, GradingStatus = GradingStatuses.AiSuggested }] };
        var submission = new AssignmentSubmission { Status = "AI_SUGGESTED" };
        _assignmentRepositoryMock.Setup(x => x.GetAttemptsByAssignmentAsync(assignment.AssignmentId, true, It.IsAny<CancellationToken>())).ReturnsAsync([confirmed, suggested]);
        _assignmentRepositoryMock.Setup(x => x.GetSubmissionsByAssignmentAsync(assignment.AssignmentId, It.IsAny<CancellationToken>())).ReturnsAsync([submission]);
        var essayId = assignment.Questions.Single().QuestionId;
        var unscored = new AssignmentAttempt { Status = AttemptStatuses.Submitted,
            StudentAnswers = [new StudentAnswer { QuestionId = essayId }] };
        var aiOnly = new AssignmentAttempt { Status = AttemptStatuses.Submitted,
            StudentAnswers = [new StudentAnswer { QuestionId = essayId, AiSuggestedScore = 7m, GradingStatus = GradingStatuses.AiSuggested }] };

        // A submitted attempt with no teacher or AI score blocks publishing and nothing is written.
        _assignmentRepositoryMock.Setup(x => x.GetAttemptsByAssignmentAsync(assignment.AssignmentId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync([confirmed, suggested, unscored]);
        var blocked = await Assert.ThrowsAsync<ConflictException>(() => _sut.PublishGradesAsync(new(assignment.AssignmentId)));
        blocked.Code.Should().Be("GRADES_NOT_COMPLETE");
        confirmed.GradesPublishedAt.Should().BeNull();
        suggested.GradesPublishedAt.Should().BeNull();

        // Unsubmitted students never block; AI-only suggestions are accepted as the teacher's confirmed grade.
        _assignmentRepositoryMock.Setup(x => x.GetAttemptsByAssignmentAsync(assignment.AssignmentId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync([confirmed, suggested, aiOnly, new AssignmentAttempt { Status = AttemptStatuses.InProgress }]);
        (await _sut.PublishGradesAsync(new(assignment.AssignmentId))).PublishedCount.Should().Be(4);
        confirmed.GradesPublishedAt.Should().NotBeNull();
        suggested.GradesPublishedAt.Should().NotBeNull();
        suggested.StudentAnswers.Single().GradingStatus.Should().Be(GradingStatuses.TeacherConfirmed);
        aiOnly.GradesPublishedAt.Should().NotBeNull();
        aiOnly.Status.Should().Be(AttemptStatuses.Graded);
        aiOnly.Score.Should().Be(7m);
        aiOnly.StudentAnswers.Single().Score.Should().Be(7m);
        aiOnly.StudentAnswers.Single().GradedBy.Should().Be(GradedByTypes.AiAssistedApproved);
        // A legacy submission scored by the AI is published too, as AI-only attempts are.
        submission.Status.Should().Be("PUBLISHED");
        (await _sut.PublishGradesAsync(new(assignment.AssignmentId))).PublishedCount.Should().Be(0);
    }

    [Fact]
    public async Task PublishGrades_ReleasesTimedOutAttemptsToo()
    {
        var assignment = SetupEssayAssignment();
        var essayId = assignment.Questions.Single().QuestionId;
        var expired = new AssignmentAttempt { Status = AttemptStatuses.Expired, Score = 6m,
            StudentAnswers = [new StudentAnswer { QuestionId = essayId, Score = 6m, GradingStatus = GradingStatuses.TeacherConfirmed }] };
        _assignmentRepositoryMock.Setup(x => x.GetAttemptsByAssignmentAsync(assignment.AssignmentId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync([expired]);
        _assignmentRepositoryMock.Setup(x => x.GetSubmissionsByAssignmentAsync(assignment.AssignmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        (await _sut.PublishGradesAsync(new(assignment.AssignmentId))).PublishedCount.Should().Be(1);

        expired.GradesPublishedAt.Should().NotBeNull("a timed-out attempt must reach the student like a graded one");
        expired.Status.Should().Be(AttemptStatuses.Expired);
        expired.Score.Should().Be(6m);
        AttemptStatuses.HasFinalScore(expired.Status).Should().BeTrue();
    }

    [Fact]
    public async Task GradeSubmission_LegacySubmissionWithSeveralEssays_IsRefusedWithoutCallingAi()
    {
        var assignment = SetupEssayAssignment();
        assignment.Questions.Add(new AssignmentQuestion { QuestionId = Guid.NewGuid(), AssignmentId = assignment.AssignmentId,
            QuestionType = "essay", Content = "Câu 2", Score = 5m });
        var submission = new AssignmentSubmission { SubmissionId = Guid.NewGuid(), AssignmentId = assignment.AssignmentId,
            Content = "Toàn bộ bài làm", Status = "Submitted" };
        _assignmentRepositoryMock.Setup(r => r.GetSubmissionByIdAsync(submission.SubmissionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(submission);

        var error = await Assert.ThrowsAsync<BadRequestException>(() =>
            _sut.GradeSubmissionAsync(new GradeSubmissionInput(submission.SubmissionId)));

        error.Code.Should().Be("LEGACY_SUBMISSION_NOT_SPLIT");
        submission.Status.Should().Be("Submitted");
        _aiClientMock.Verify(x => x.EvaluateSingleQuestionAsync(It.IsAny<SingleQuestionGradingRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
