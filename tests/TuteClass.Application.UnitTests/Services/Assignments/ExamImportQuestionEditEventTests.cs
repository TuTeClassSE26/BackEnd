using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamImportQuestionEditEventTests
{
    private readonly Mock<IExamImportJobRepository> _jobs = new();
    private readonly Mock<IProcessedEventRepository> _processed = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IApplicationTransaction> _transaction = new();
    private readonly AssignmentService _service;

    public ExamImportQuestionEditEventTests()
    {
        _unitOfWork.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_transaction.Object);
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _processed.Setup(p => p.AddAsync(It.IsAny<ProcessedEvent>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _transaction.Setup(t => t.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        _service = AssignmentServiceFactory.Create(
            Mock.Of<ICurrentUser>(),
            Mock.Of<IUserRepository>(),
            Mock.Of<IAssignmentRepository>(),
            examImportJobRepository: _jobs.Object,
            unitOfWork: _unitOfWork.Object,
            objectStorageService: Mock.Of<IObjectStorageService>(),
            storageOptions: Microsoft.Extensions.Options.Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" }),
            logger: Mock.Of<ILogger<AssignmentService>>(),
            processedEventRepository: _processed.Object);
    }

    [Fact]
    public async Task HandleQuestionEditCompleted_ValidatesLikePatchAndStoresProposal()
    {
        var jobId = Guid.NewGuid();
        var editId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var optionA = Guid.NewGuid();
        var command = new QuestionEditAiCommand(
            1,
            editId,
            jobId,
            QuestionEditAiContract.JobType,
            editId.ToString(),
            DateTime.UtcNow,
            editId,
            questionId,
            "Rút gọn",
            new QuestionEditSnapshot(
                "Đề cũ",
                "MCQ",
                null,
                2.0m,
                3,
                [new QuestionEditChoiceSnapshot("A", "Một", true, 1, optionA), new QuestionEditChoiceSnapshot("B", "Hai", false, 2)]),
            [],
            null,
            null,
            "bucket");
        var edit = new ExamImportQuestionAiEdit
        {
            EditId = editId,
            JobId = jobId,
            QuestionId = questionId,
            Status = ExamImportQuestionAiEditStatuses.Queued,
            RequestJson = QuestionEditAiContract.Serialize(command)
        };
        _jobs.Setup(j => j.GetQuestionAiEditAsync(jobId, editId, It.IsAny<CancellationToken>())).ReturnsAsync(edit);

        await _service.HandleQuestionEditCompletedEventAsync(new QuestionEditCompletedEvent(
            1,
            Guid.NewGuid(),
            jobId,
            editId,
            questionId,
            editId.ToString(),
            DateTime.UtcNow,
            "completed",
            new QuestionEditResultJson(
                "Đề mới $x$",
                "MCQ",
                "Vì A",
                null,
                [
                    new QuestionEditChoiceSnapshot("A", "Một", true, 1),
                    new QuestionEditChoiceSnapshot("B", "Hai", false, 2)
                ])));

        edit.Status.Should().Be(ExamImportQuestionAiEditStatuses.Completed);
        var stored = JsonSerializer.Deserialize<QuestionEditStoredResult>(edit.ResultJson!, QuestionEditAiContract.JsonOptions);
        stored.Should().NotBeNull();
        stored!.Content.Should().Be("Đề mới $x$");
        stored.Score.Should().Be(2.0m);
        stored.OrderIndex.Should().Be(3);
        stored.Choices.Should().Contain(choice => choice.OptionId == optionA && choice.IsCorrect);
        _jobs.Verify(j => j.UpdateQuestionAiEdit(edit), Times.Once);
    }

    [Fact]
    public async Task HandleQuestionEditCompleted_CarriesNeedsVisualToTheTeacher()
    {
        var jobId = Guid.NewGuid();
        var editId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var command = new QuestionEditAiCommand(
            1, editId, jobId, QuestionEditAiContract.JobType, null, DateTime.UtcNow, editId, questionId, "thêm hình minh họa",
            new QuestionEditSnapshot("Đề", "ESSAY", null, 1, 1, []), [], null, null, "bucket");
        var edit = new ExamImportQuestionAiEdit
        {
            EditId = editId,
            JobId = jobId,
            QuestionId = questionId,
            Status = ExamImportQuestionAiEditStatuses.Queued,
            RequestJson = QuestionEditAiContract.Serialize(command)
        };
        _jobs.Setup(j => j.GetQuestionAiEditAsync(jobId, editId, It.IsAny<CancellationToken>())).ReturnsAsync(edit);

        await _service.HandleQuestionEditCompletedEventAsync(new QuestionEditCompletedEvent(
            1, Guid.NewGuid(), jobId, editId, questionId, null, DateTime.UtcNow, "completed",
            new QuestionEditResultJson("Cho đường tròn (O; 5 cm), dây AB = 8 cm. Kẻ OH vuông góc với AB tại H. Tính OH.",
                "ESSAY", null, null, [], NeedsVisual: true)));

        edit.Status.Should().Be(ExamImportQuestionAiEditStatuses.Completed);
        AssignmentService.MapAiEdit(edit).NeedsVisual.Should().BeTrue();
    }

    [Fact]
    public void MapAiEdit_ReadsResultsStoredBeforeNeedsVisualExisted()
    {
        var edit = new ExamImportQuestionAiEdit
        {
            EditId = Guid.NewGuid(),
            JobId = Guid.NewGuid(),
            QuestionId = Guid.NewGuid(),
            Status = ExamImportQuestionAiEditStatuses.Queued,
        };
        edit.MarkCompleted("""{"content":"Đề","questionType":"ESSAY","explanation":null,"warning":null,"score":1,"orderIndex":1,"choices":[]}""");
        var dto = AssignmentService.MapAiEdit(edit);
        dto.ProposedQuestion.Should().NotBeNull();
        dto.NeedsVisual.Should().BeFalse();
    }

    [Fact]
    public async Task HandleQuestionEditCompleted_InvalidMcq_MarksFailed()
    {
        var jobId = Guid.NewGuid();
        var editId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var command = new QuestionEditAiCommand(
            1, editId, jobId, QuestionEditAiContract.JobType, null, DateTime.UtcNow, editId, questionId, "sửa",
            new QuestionEditSnapshot("Đề", "MCQ", null, 1, 1, []), [], null, null, "bucket");
        var edit = new ExamImportQuestionAiEdit
        {
            EditId = editId,
            JobId = jobId,
            QuestionId = questionId,
            Status = ExamImportQuestionAiEditStatuses.Queued,
            RequestJson = QuestionEditAiContract.Serialize(command)
        };
        _jobs.Setup(j => j.GetQuestionAiEditAsync(jobId, editId, It.IsAny<CancellationToken>())).ReturnsAsync(edit);

        await _service.HandleQuestionEditCompletedEventAsync(new QuestionEditCompletedEvent(
            1, Guid.NewGuid(), jobId, editId, questionId, null, DateTime.UtcNow, "completed",
            new QuestionEditResultJson("Đề", "MCQ", null, null, [new QuestionEditChoiceSnapshot("A", "Một", false, 1)])));

        edit.Status.Should().Be(ExamImportQuestionAiEditStatuses.Failed);
        edit.ErrorMessage.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task HandleQuestionEditCompleted_ZeroBasedChoiceOrder_IsRenumbered()
    {
        var jobId = Guid.NewGuid();
        var editId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var command = new QuestionEditAiCommand(
            1, editId, jobId, QuestionEditAiContract.JobType, null, DateTime.UtcNow, editId, questionId, "Đổi TN",
            new QuestionEditSnapshot("Đề", "ESSAY", null, 0.5m, 1, []), [], null, null, "bucket");
        var edit = new ExamImportQuestionAiEdit
        {
            EditId = editId,
            JobId = jobId,
            QuestionId = questionId,
            Status = ExamImportQuestionAiEditStatuses.Queued,
            RequestJson = QuestionEditAiContract.Serialize(command)
        };
        _jobs.Setup(j => j.GetQuestionAiEditAsync(jobId, editId, It.IsAny<CancellationToken>())).ReturnsAsync(edit);

        await _service.HandleQuestionEditCompletedEventAsync(new QuestionEditCompletedEvent(
            1, Guid.NewGuid(), jobId, editId, questionId, null, DateTime.UtcNow, "completed",
            new QuestionEditResultJson(
                "Đề MCQ",
                "MCQ",
                null,
                null,
                [
                    new QuestionEditChoiceSnapshot("A", "k = R^2", false, 0),
                    new QuestionEditChoiceSnapshot("B", "k = NA/R", false, 1),
                    new QuestionEditChoiceSnapshot("C", "k = R/NA", true, 2),
                    new QuestionEditChoiceSnapshot("D", "k = R NA", false, 3)
                ])));

        edit.Status.Should().Be(ExamImportQuestionAiEditStatuses.Completed);
        var stored = JsonSerializer.Deserialize<QuestionEditStoredResult>(edit.ResultJson!, QuestionEditAiContract.JsonOptions);
        stored!.Choices.Select(choice => choice.OrderIndex).Should().Equal(1, 2, 3, 4);
        stored.Choices.Should().ContainSingle(choice => choice.IsCorrect && choice.Label == "C");
    }
}
