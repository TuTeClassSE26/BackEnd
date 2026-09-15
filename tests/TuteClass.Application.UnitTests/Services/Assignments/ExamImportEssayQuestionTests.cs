using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamImportEssayQuestionTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _teacherId = Guid.NewGuid();
    private readonly Mock<IExamImportJobRepository> _jobRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IObjectStorageService> _objectStorageServiceMock = new();
    private readonly AssignmentService _service;

    public ExamImportEssayQuestionTests()
    {
        var currentUser = MockCurrentUser.CreateAuthenticated(_userId);
        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(u => u.GetTeacherProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = _teacherId, UserId = _userId });

        _service = AssignmentServiceFactory.Create(
            currentUser.Object,
            userRepository.Object,
            Mock.Of<IAssignmentRepository>(),
            examImportJobRepository: _jobRepositoryMock.Object,
            unitOfWork: _unitOfWorkMock.Object,
            objectStorageService: _objectStorageServiceMock.Object,
            storageOptions: Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" }));
    }

    [Fact]
    public async Task UpdateQuestion_EssayWithEmptyChoices_PersistsEssayCorrection()
    {
        var jobId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var job = CreateJob(jobId);
        SetupJob(job, CreateAiResult(questionId, "ESSAY", score: 10.0m, withChoices: false));

        var result = await _service.UpdateQuestionAsync(
            jobId,
            questionId,
            new UpdateExamImportQuestionInput(
                Content: "Trình bày lời giải",
                QuestionType: "ESSAY",
                Score: 10.0m,
                OrderIndex: 1,
                Explanation: "Cách giải mẫu",
                Choices: []));

        result.QuestionType.Should().Be("ESSAY");
        result.Choices.Should().BeEmpty();
        result.Explanation.Should().Be("Cách giải mẫu");
        _jobRepositoryMock.Verify(
            j => j.AddCorrectionAsync(
                It.Is<ExamImportQuestionCorrection>(c =>
                    c.QuestionType == "ESSAY" &&
                    c.ChoicesJson == "[]" &&
                    c.Explanation == "Cách giải mẫu"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task UpdateQuestion_EssayWithChoices_ThrowsEssayChoicesNotAllowed()
    {
        var jobId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var job = CreateJob(jobId);
        SetupJob(job, CreateAiResult(questionId, "ESSAY", score: 10.0m, withChoices: false));

        var act = () => _service.UpdateQuestionAsync(
            jobId,
            questionId,
            new UpdateExamImportQuestionInput(
                Content: "Trình bày lời giải",
                QuestionType: "ESSAY",
                Score: 10.0m,
                OrderIndex: 1,
                Explanation: null,
                Choices:
                [
                    new UpdateExamImportChoiceInput(Guid.NewGuid(), "A", true, 1)
                ]));

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("ESSAY_CHOICES_NOT_ALLOWED");
    }

    [Fact]
    public async Task VerifyImport_PureEssayExam_Succeeds()
    {
        var jobId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var job = CreateJob(jobId);
        SetupJob(job, CreateAiResult(questionId, "ESSAY", score: 10.0m, withChoices: false));
        _jobRepositoryMock
            .Setup(j => j.GetCorrectionsByJobIdAsync(jobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ExamImportQuestionCorrection
                {
                    JobId = jobId,
                    QuestionId = questionId,
                    Content = "Trình bày lời giải",
                    QuestionType = "ESSAY",
                    Score = 10.0m,
                    OrderIndex = 1,
                    ChoicesJson = "[]",
                    Explanation = null
                }
            ]);

        var result = await _service.VerifyImportAsync(jobId);

        result.Status.Should().Be("VERIFIED");
        job.Status.Should().Be(ExamImportStatus.Verified);
    }

    private ExamImportJob CreateJob(Guid jobId) => new()
    {
        JobId = jobId,
        TeacherId = _teacherId,
        ExamName = "Essay exam",
        SubjectId = Guid.NewGuid(),
        GradeId = "Grade10",
        SessionId = Guid.NewGuid(),
        ResultBucket = "result-bucket",
        ResultKey = "result.json",
        Status = ExamImportStatus.ReviewRequired,
        Progress = 100
    };

    private static ExamImportParsedResult CreateAiResult(
        Guid questionId,
        string questionType,
        decimal score,
        bool withChoices)
    {
        IReadOnlyList<ExamImportParsedChoice>? choices = withChoices
            ?
            [
                new ExamImportParsedChoice(Guid.NewGuid(), "A", true, 1),
                new ExamImportParsedChoice(Guid.NewGuid(), "B", false, 2)
            ]
            : [];

        return new ExamImportParsedResult(
            "Essay exam",
            "Toán",
            "10",
            45,
            10.0m,
            [
                new ExamImportParsedQuestion(
                    questionId,
                    1,
                    questionType,
                    "Trình bày lời giải",
                    score,
                    null,
                    choices,
                    null,
                    null)
            ],
            []);
    }

    private void SetupJob(ExamImportJob job, ExamImportParsedResult aiResult)
    {
        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(job.JobId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        _jobRepositoryMock
            .Setup(j => j.GetCorrectionsByJobIdAsync(job.JobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _jobRepositoryMock
            .Setup(j => j.GetCorrectionAsync(job.JobId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ExamImportQuestionCorrection?)null);

        var json = JsonSerializer.Serialize(aiResult);
        _objectStorageServiceMock
            .Setup(s => s.DownloadAsync(job.ResultBucket!, job.ResultKey!, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes(json)));
    }
}
