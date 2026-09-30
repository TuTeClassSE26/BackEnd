using FluentAssertions;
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
                            new StepEvaluationDto(1, "S1", isEmpty ? "failed" : "passed", false, false, isEmpty ? req.MaxScore : 0.0m, isEmpty ? "Chưa thực hiện bước này" : "Thực hiện tốt", "LLM", "x=1", 0.95m)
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

        var serviceScopeFactoryMock = new Mock<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>();

        _sut = new EssayGradingService(
            _assignmentRepositoryMock.Object,
            _examImportJobRepositoryMock.Object,
            _outboxRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _aiClientMock.Object,
            _objectStorageServiceMock.Object,
            serviceScopeFactoryMock.Object,
            _loggerMock.Object);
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
        var question = new AssignmentQuestion { QuestionId = questionId, AssignmentId = assignmentId };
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
        result.IsOfficial.Should().BeTrue();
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
    public async Task GetRubricAsync_WhenInvalidJson_LogsWarningReturnsNull()
    {
        var id = Guid.NewGuid();
        var qId = Guid.NewGuid();
        var question = new AssignmentQuestion { QuestionId = qId, Rubric = "{{invalid json}}" };
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(id, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Assignment { AssignmentId = id, Questions = [question] });

        var result = await _sut.GetRubricAsync(id, qId);
        result.Should().BeNull();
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

        _assignmentRepositoryMock.Setup(r => r.GetPublishedExamsForStudentAsync(Guid.Empty, It.IsAny<CancellationToken>()))
            .ReturnsAsync([assignment]);
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(assignmentId, It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _assignmentRepositoryMock.Setup(r => r.GetSubmissionsByAssignmentAsync(assignmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _assignmentRepositoryMock.Setup(r => r.GetAttemptsByAssignmentAsync(assignmentId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await _sut.ConfirmAndRegradeAsync(new ConfirmRubricInput(rubricId, ApplyRegrade: true));

        result.IsOfficial.Should().BeTrue();
        result.RegradeTriggered.Should().BeTrue();
        result.BatchJobId.Should().NotBeNull();
        result.Message.Should().Contain("chấm lại");
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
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

        _assignmentRepositoryMock.Setup(r => r.GetPublishedExamsForStudentAsync(Guid.Empty, It.IsAny<CancellationToken>()))
            .ReturnsAsync([assignment]);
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
    public async Task StartBatchGradeJobAsync_WhenAssignmentNotFound_ThrowsKeyNotFound()
    {
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(It.IsAny<Guid>(), true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Assignment?)null);

        var act = () => _sut.StartBatchGradeJobAsync(new StartBatchGradeJobInput(Guid.NewGuid()));

        await act.Should().ThrowAsync<KeyNotFoundException>();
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
        var sub1 = new AssignmentSubmission { SubmissionId = Guid.NewGuid(), Status = "Graded" };
        var sub2 = new AssignmentSubmission { SubmissionId = Guid.NewGuid(), Status = "Graded" };

        _assignmentRepositoryMock.Setup(r => r.GetSubmissionsByAssignmentAsync(assignmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([sub1, sub2]);
        _assignmentRepositoryMock.Setup(r => r.GetAttemptsByAssignmentAsync(assignmentId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await _sut.PublishGradesAsync(new PublishGradesInput(assignmentId));

        result.PublishedCount.Should().Be(2);
        result.AssignmentId.Should().Be(assignmentId);
        sub1.Status.Should().Be("PUBLISHED");
        sub2.Status.Should().Be("PUBLISHED");
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
