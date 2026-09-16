using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.EssayGrading;
using TuteClass.Application.Services.EssayGrading.Models;
using TuteClass.Domain.Entities.Assignments;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.EssayGrading;

public sealed class EssayGradingServiceTests
{
    private readonly Mock<IAssignmentRepository> _assignmentRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ILogger<EssayGradingService>> _loggerMock = new();
    private readonly EssayGradingService _sut;

    public EssayGradingServiceTests()
    {
        _sut = new EssayGradingService(
            _assignmentRepositoryMock.Object,
            _unitOfWorkMock.Object,
            _loggerMock.Object);
    }

    [Fact]
    public async Task GenerateRubricAsync_ShouldGenerateCurriculumSteps_MatchingMaxScore()
    {
        // Arrange
        var input = new GenerateRubricInput(
            QuestionContent: @"Giải phương trình căn bậc hai: \sqrt{2x - 1} = x - 1",
            MaxScore: 10.0m,
            SessionInfo: new SessionInfoDto(
                ClassName: "Lớp 10A1",
                GradeLevel: "10",
                Subject: "Toán",
                ChapterTitle: "Chương 3: Hàm số bậc hai và đồ thị",
                LessonTitle: "Bài 2: Phương trình quy về phương trình bậc hai"));

        // Act
        var result = await _sut.GenerateRubricAsync(input);

        // Assert
        result.Should().NotBeNull();
        result.IsOfficial.Should().BeFalse("Generated rubric must start as draft/unofficial");
        result.Steps.Should().NotBeEmpty();
        result.Steps.Sum(s => s.MaxScore).Should().Be(10.0m);
        result.Steps.Should().Contain(s => s.Description.Contains("điều kiện xác định"));
    }

    [Fact]
    public async Task EvaluateSingleQuestionAsync_WhenNoOfficialRubric_ShouldEmitWarningBanner()
    {
        // Arrange
        var input = new EvaluateSingleQuestionInput(
            AssignmentId: Guid.NewGuid(),
            QuestionId: Guid.NewGuid(),
            QuestionContent: "Giải phương trình 2x - 1 = 0",
            StudentAnswerText: "Ta có 2x = 1 suy ra x = 1/2. Vậy nghiệm phương trình là x = 1/2.",
            SessionInfo: new SessionInfoDto(LessonTitle: "Phương trình bậc nhất"));

        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Assignment?)null);

        // Act
        var result = await _sut.EvaluateSingleQuestionAsync(input);

        // Assert
        result.HasOfficialRubric.Should().BeFalse();
        result.Warning.Should().NotBeNullOrEmpty();
        result.Warning.Should().Contain("Chưa có Barem chính thức");
        result.Warning.Should().Contain("Phương trình bậc nhất");
        result.Score.Should().BeGreaterThan(0);
        result.StepResults.Should().NotBeEmpty();
    }

    [Fact]
    public async Task EvaluateSingleQuestionAsync_WhenAlternativeMethodUsed_ShouldDetectAndAwardFullScore()
    {
        // Arrange
        var rubric = new RubricDto(
            RubricId: Guid.NewGuid(),
            AssignmentId: Guid.NewGuid(),
            QuestionId: Guid.NewGuid(),
            IsOfficial: true,
            SessionInfo: null,
            Steps:
            [
                new(1, "Phân tích đa thức thành nhân tử", 5.0m),
                new(2, "Kết luận các nghiệm", 5.0m)
            ],
            TotalScore: 10.0m,
            UpdatedAt: DateTime.UtcNow);

        // Student uses Viète theorem instead of factoring
        var input = new EvaluateSingleQuestionInput(
            AssignmentId: rubric.AssignmentId,
            QuestionId: rubric.QuestionId,
            QuestionContent: "Tìm nghiệm phương trình x^2 - 5x + 6 = 0",
            StudentAnswerText: "Áp dụng định lý Vi-ét: ta có x1 + x2 = 5 và x1 * x2 = 6, nhẩm được hai nghiệm là x1 = 2 và x2 = 3.",
            Rubric: rubric);

        // Act
        var result = await _sut.EvaluateSingleQuestionAsync(input);

        // Assert
        result.HasOfficialRubric.Should().BeTrue();
        result.Warning.Should().BeNull();
        result.DetectedAlternativeMethod.Should().BeTrue();
        result.Score.Should().Be(10.0m);
        result.StepResults.Should().AllSatisfy(s => s.Status.Should().Be("passed"));
    }

    [Fact]
    public async Task ProcessOcrAsync_ShouldExtractFormattedFormulasAndSteps()
    {
        // Arrange
        var input = new OcrProcessInput(ImageUrl: "https://s3.aws.com/submissions/student1.jpg");

        // Act
        var result = await _sut.ProcessOcrAsync(input);

        // Assert
        result.Should().NotBeNull();
        result.Confidence.Should().BeGreaterThan(0.9m);
        result.StudentSteps.Should().NotBeEmpty();
        result.ExtractedText.Should().Contain("Bước");
    }

    [Fact]
    public async Task ConfirmAndRegradeAsync_ShouldLockRubricAsOfficial_AndStartBatchJob()
    {
        // Arrange
        var rubricId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();
        var assignment = new Assignment
        {
            AssignmentId = assignmentId,
            Title = "Kiểm tra 15 phút",
            Status = "Published",
            Rubric = $"{{\"rubricId\":\"{rubricId}\",\"assignmentId\":\"{assignmentId}\",\"isOfficial\":false,\"steps\":[]}}"
        };

        _assignmentRepositoryMock.Setup(r => r.GetPublishedExamsForStudentAsync(Guid.Empty, It.IsAny<CancellationToken>()))
            .ReturnsAsync([assignment]);
        _assignmentRepositoryMock.Setup(r => r.GetAssignmentByIdAsync(assignmentId, It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(assignment);
        _assignmentRepositoryMock.Setup(r => r.GetSubmissionsByAssignmentAsync(assignmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _assignmentRepositoryMock.Setup(r => r.GetAttemptsByAssignmentAsync(assignmentId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        // Act
        var result = await _sut.ConfirmAndRegradeAsync(new ConfirmRubricInput(RubricId: rubricId, ApplyRegrade: true));

        // Assert
        result.IsOfficial.Should().BeTrue();
        result.RegradeTriggered.Should().BeTrue();
        result.BatchJobId.Should().NotBeNull();
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }
}
