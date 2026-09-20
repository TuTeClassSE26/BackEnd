using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamImportQuestionAiEditTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _teacherId = Guid.NewGuid();
    private readonly Mock<IExamImportJobRepository> _jobRepository = new();
    private readonly Mock<IOutboxRepository> _outboxRepository = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IObjectStorageService> _storage = new();
    private readonly AssignmentService _service;

    public ExamImportQuestionAiEditTests()
    {
        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(u => u.GetTeacherProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = _teacherId, UserId = _userId });

        _service = AssignmentServiceFactory.Create(
            MockCurrentUser.CreateAuthenticated(_userId).Object,
            userRepository.Object,
            Mock.Of<IAssignmentRepository>(),
            examImportJobRepository: _jobRepository.Object,
            outboxRepository: _outboxRepository.Object,
            unitOfWork: _unitOfWork.Object,
            objectStorageService: _storage.Object,
            storageOptions: Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" }));
    }

    [Fact]
    public async Task RequestQuestionAiEdit_ReviewJob_CreatesOutboxAndQueuedEdit()
    {
        var jobId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var job = ReviewJob(jobId);
        var parsed = Parsed(questionId, content: "Đề ![h](fig_q.png)", image: "fig_cover.png");
        SetupJobAndStorage(job, parsed);

        ExamImportQuestionAiEdit? savedEdit = null;
        OutboxMessage? savedOutbox = null;
        _jobRepository
            .Setup(r => r.AddQuestionAiEditAsync(It.IsAny<ExamImportQuestionAiEdit>(), It.IsAny<CancellationToken>()))
            .Callback<ExamImportQuestionAiEdit, CancellationToken>((edit, _) => savedEdit = edit)
            .Returns(Task.CompletedTask);
        _outboxRepository
            .Setup(r => r.AddAsync(It.IsAny<OutboxMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboxMessage, CancellationToken>((message, _) => savedOutbox = message)
            .Returns(Task.CompletedTask);

        var result = await _service.RequestQuestionAiEditAsync(jobId, questionId, new RequestExamImportQuestionAiEditInput(
            Prompt: "Rút gọn đề",
            Content: "Đề ![h](fig_q.png) [file](notes.pdf)",
            QuestionType: "MCQ",
            Explanation: "Lời giải ![s](sol.png)",
            Choices:
            [
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "A", true, 1, "A"),
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "B", false, 2, "B")
            ]));

        result.Status.Should().Be("queued");
        savedEdit.Should().NotBeNull();
        savedEdit!.Prompt.Should().Be("Rút gọn đề");
        savedOutbox.Should().NotBeNull();
        savedOutbox!.EventType.Should().Be(QuestionEditAiContract.EventType);
        savedOutbox.Payload.Should().Contain("fig_cover.png");
        savedOutbox.Payload.Should().Contain("fig_q.png");
        savedOutbox.Payload.Should().Contain("sol.png");
        savedOutbox.Payload.Should().Contain("notes.pdf");
        savedOutbox.Payload.Should().Contain("question.edit");
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RequestQuestionAiEdit_NonReviewJob_IsRejected()
    {
        var jobId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var job = ReviewJob(jobId);
        job.Status = ExamImportStatus.Verified;
        SetupJobAndStorage(job, Parsed(questionId));

        var act = () => _service.RequestQuestionAiEditAsync(jobId, questionId, new RequestExamImportQuestionAiEditInput(
            Prompt: "Sửa công thức",
            Content: "Câu hỏi",
            QuestionType: "MCQ",
            Explanation: null,
            Choices:
            [
                new UpdateExamImportChoiceInput(null, "A", true, 1),
                new UpdateExamImportChoiceInput(null, "B", false, 2)
            ]));

        var exception = await act.Should().ThrowAsync<BadRequestException>();
        exception.Which.Code.Should().Be("INVALID_JOB_STATUS");
        _outboxRepository.Verify(r => r.AddAsync(It.IsAny<OutboxMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetQuestionAiEdit_Completed_ReturnsProposedQuestion()
    {
        var jobId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var editId = Guid.NewGuid();
        var optionId = Guid.NewGuid();
        SetupJobAndStorage(ReviewJob(jobId), Parsed(questionId));
        var stored = new QuestionEditStoredResult(
            Content: "Đề đã rút gọn",
            QuestionType: "MCQ",
            Explanation: "Vì A",
            Warning: "Kiểm tra công thức",
            Score: 1.0m,
            OrderIndex: 1,
            Choices: [new ExamImportReviewChoiceDto(optionId, "Hai", true, 1, "A"), new ExamImportReviewChoiceDto(Guid.NewGuid(), "Ba", false, 2, "B")]);
        _jobRepository
            .Setup(r => r.GetQuestionAiEditAsync(jobId, editId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExamImportQuestionAiEdit
            {
                EditId = editId,
                JobId = jobId,
                QuestionId = questionId,
                Status = ExamImportQuestionAiEditStatuses.Completed,
                ResultJson = JsonSerializer.Serialize(stored, QuestionEditAiContract.JsonOptions)
            });

        var result = await _service.GetQuestionAiEditAsync(jobId, editId);

        result.Status.Should().Be("completed");
        result.Warning.Should().Be("Kiểm tra công thức");
        result.ProposedQuestion.Should().NotBeNull();
        result.ProposedQuestion!.Content.Should().Be("Đề đã rút gọn");
        result.ProposedQuestion.Choices.Should().HaveCount(2);
        result.ProposedQuestion.Score.Should().Be(1.0m);
    }

    private ExamImportJob ReviewJob(Guid jobId) => new()
    {
        JobId = jobId,
        TeacherId = _teacherId,
        ExamName = "Đề",
        SubjectId = Guid.NewGuid(),
        GradeId = "Grade10",
        SessionId = Guid.NewGuid(),
        OriginalFileName = "de.pdf",
        ResultBucket = "result-bucket",
        ResultKey = "imports/job/result.json",
        PreviewKey = $"imports/{jobId}/preview.pdf",
        Status = ExamImportStatus.ReviewRequired
    };

    private static ExamImportParsedResult Parsed(Guid questionId, string content = "Câu hỏi", string? image = null) => new(
        ExamName: "Đề",
        Subject: "Toán",
        Grade: "10",
        DurationMinutes: 45,
        TotalScore: 10m,
        Questions:
        [
            new ExamImportParsedQuestion(
                QuestionId: questionId,
                OrderIndex: 1,
                QuestionType: "MCQ",
                Content: content,
                Score: 1.0m,
                Explanation: null,
                Choices:
                [
                    new ExamImportParsedChoice(Guid.NewGuid(), "A", true, 1),
                    new ExamImportParsedChoice(Guid.NewGuid(), "B", false, 2)
                ],
                Options: null,
                ReviewIssues: null,
                Image: image)
        ],
        ReviewIssues: []);

    private void SetupJobAndStorage(ExamImportJob job, ExamImportParsedResult parsed)
    {
        _jobRepository
            .Setup(j => j.GetByIdAsync(job.JobId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        _jobRepository
            .Setup(j => j.GetCorrectionsByJobIdAsync(job.JobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var json = JsonSerializer.Serialize(parsed);
        _storage
            .Setup(s => s.DownloadAsync(job.ResultBucket!, job.ResultKey!, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes(json)));
    }
}
