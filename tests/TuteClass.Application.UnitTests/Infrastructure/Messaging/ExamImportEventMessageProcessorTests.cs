using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Infrastructure.Messaging;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.UnitTests.Infrastructure.Messaging;

public sealed class ExamImportEventMessageProcessorTests
{
    private readonly Mock<IAssignmentService> _eventServiceMock = new();
    private readonly ExamImportEventMessageProcessor _processor;

    public ExamImportEventMessageProcessorTests()
    {
        _eventServiceMock
            .Setup(service => service.HandleProgressEventAsync(
                It.IsAny<ExamImportProgressEvent>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _eventServiceMock
            .Setup(service => service.HandleCompletedEventAsync(
                It.IsAny<ExamImportCompletedEvent>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _eventServiceMock
            .Setup(service => service.HandleFailedEventAsync(
                It.IsAny<ExamImportFailedEvent>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _eventServiceMock
            .Setup(service => service.HandleQuestionEditCompletedEventAsync(
                It.IsAny<QuestionEditCompletedEvent>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _eventServiceMock
            .Setup(service => service.HandleQuestionEditFailedEventAsync(
                It.IsAny<QuestionEditFailedEvent>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        _processor = new ExamImportEventMessageProcessor(_eventServiceMock.Object);
    }

    [Fact]
    public void RoutingConstants_MatchRealAiV1Contract()
    {
        ExamImportAiContract.RequestedRoutingKey.Should().Be("exam.import.requested.v1");
        ExamImportAiContract.ProgressRoutingKey.Should().Be("exam.import.progressed.v1");
        ExamImportAiContract.CompletedRoutingKey.Should().Be("exam.import.completed.v1");
        ExamImportAiContract.FailedRoutingKey.Should().Be("exam.import.failed.v1");
        ExamImportAiContract.EventBindingPattern.Should().Be("exam.import.*.v1");
        QuestionEditAiContract.RequestedRoutingKey.Should().Be("question.edit.requested.v1");
        QuestionEditAiContract.CompletedRoutingKey.Should().Be("question.edit.completed.v1");
        QuestionEditAiContract.FailedRoutingKey.Should().Be("question.edit.failed.v1");
        QuestionEditAiContract.EventBindingPattern.Should().Be("question.edit.*.v1");
        DocumentPreviewAiContract.RequestedRoutingKey.Should().Be("document.preview.requested.v1");
        DocumentPreviewAiContract.EventType.Should().Be("DocumentPreviewRequested");
    }

    [Fact]
    public async Task ProcessAsync_ExactAiProgressJson_DispatchesProgressRouteAndFields()
    {
        var eventId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var documentId = Guid.NewGuid();
        var body = Utf8($$"""
            {
              "schemaVersion": 1,
              "eventId": "{{eventId}}",
              "jobId": "{{jobId}}",
              "correlationId": "corr-progress",
              "documentId": "{{documentId}}",
              "occurredAt": "2026-08-26T04:05:06Z",
              "stage": "extracting",
              "progressPercent": 45
            }
            """);

        await _processor.ProcessAsync("exam.import.progressed.v1", body);

        _eventServiceMock.Verify(service => service.HandleProgressEventAsync(
            It.Is<ExamImportProgressEvent>(evt =>
                evt.SchemaVersion == 1 &&
                evt.EventId == eventId &&
                evt.JobId == jobId &&
                evt.CorrelationId == "corr-progress" &&
                evt.DocumentId == documentId &&
                evt.Stage == "extracting" &&
                evt.ProgressPercent == 45 &&
                evt.OccurredAt == new DateTime(2026, 8, 26, 4, 5, 6, DateTimeKind.Utc)),
            It.IsAny<CancellationToken>()), Times.Once);
        _eventServiceMock.Verify(service => service.HandleCompletedEventAsync(
            It.IsAny<ExamImportCompletedEvent>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _eventServiceMock.Verify(service => service.HandleFailedEventAsync(
            It.IsAny<ExamImportFailedEvent>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessAsync_ExactAiCompletedJson_DispatchesNestedArtifactContract()
    {
        var eventId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var documentId = Guid.NewGuid();
        var body = Utf8($$"""
            {
              "schemaVersion": 1,
              "eventId": "{{eventId}}",
              "jobId": "{{jobId}}",
              "correlationId": "corr-completed",
              "documentId": "{{documentId}}",
              "occurredAt": "2026-08-26T04:05:06Z",
              "status": "reviewRequired",
              "result": {
                "key": "imports/job/result.json",
                "bucket": "artifact-bucket",
                "etag": "result-etag",
                "contentType": "application/json"
              },
              "preview": {
                "key": "imports/job/preview.pdf",
                "bucket": "artifact-bucket",
                "etag": "preview-etag",
                "contentType": "application/pdf"
              },
              "issueSummary": {
                "low": 1,
                "medium": 2,
                "high": 3,
                "critical": 4
              }
            }
            """);

        await _processor.ProcessAsync("exam.import.completed.v1", body);

        _eventServiceMock.Verify(service => service.HandleCompletedEventAsync(
            It.Is<ExamImportCompletedEvent>(evt =>
                evt.SchemaVersion == 1 &&
                evt.EventId == eventId &&
                evt.JobId == jobId &&
                evt.DocumentId == documentId &&
                evt.Status == "reviewRequired" &&
                evt.Result.Key == "imports/job/result.json" &&
                evt.Result.Bucket == "artifact-bucket" &&
                evt.Result.ETag == "result-etag" &&
                evt.Result.ContentType == "application/json" &&
                evt.Preview.Key == "imports/job/preview.pdf" &&
                evt.Preview.ETag == "preview-etag" &&
                evt.IssueSummary.Low == 1 &&
                evt.IssueSummary.Medium == 2 &&
                evt.IssueSummary.High == 3 &&
                evt.IssueSummary.Critical == 4),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessAsync_ExactAiFailedJson_DispatchesFailureContract()
    {
        var eventId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var documentId = Guid.NewGuid();
        var body = Utf8($$"""
            {
              "schemaVersion": 1,
              "eventId": "{{eventId}}",
              "jobId": "{{jobId}}",
              "correlationId": "corr-failed",
              "documentId": "{{documentId}}",
              "occurredAt": "2026-08-26T04:05:06Z",
              "status": "failed",
              "errorCode": "OCR_ERROR",
              "errorMessage": "OCR provider timed out",
              "retryable": true
            }
            """);

        await _processor.ProcessAsync("exam.import.failed.v1", body);

        _eventServiceMock.Verify(service => service.HandleFailedEventAsync(
            It.Is<ExamImportFailedEvent>(evt =>
                evt.EventId == eventId &&
                evt.JobId == jobId &&
                evt.DocumentId == documentId &&
                evt.Status == "failed" &&
                evt.ErrorCode == "OCR_ERROR" &&
                evt.ErrorMessage == "OCR provider timed out" &&
                evt.Retryable),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessAsync_QuestionEditCompletedJson_DispatchesCompletedEdit()
    {
        var eventId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var editId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var body = Utf8($$"""
            {
              "schemaVersion": 1,
              "eventId": "{{eventId}}",
              "jobId": "{{jobId}}",
              "editId": "{{editId}}",
              "questionId": "{{questionId}}",
              "occurredAt": "2026-08-26T04:05:06Z",
              "status": "completed",
              "resultJson": {
                "content": "Đề mới",
                "questionType": "MCQ",
                "explanation": "Vì A",
                "warning": null,
                "choices": [
                  { "label": "A", "content": "1", "isCorrect": true, "orderIndex": 1 },
                  { "label": "B", "content": "2", "isCorrect": false, "orderIndex": 2 }
                ]
              }
            }
            """);

        await _processor.ProcessAsync("question.edit.completed.v1", body);

        _eventServiceMock.Verify(service => service.HandleQuestionEditCompletedEventAsync(
            It.Is<QuestionEditCompletedEvent>(evt =>
                evt.EditId == editId &&
                evt.QuestionId == questionId &&
                evt.ResultJson.Content == "Đề mới" &&
                evt.ResultJson.QuestionType == "MCQ" &&
                evt.ResultJson.Choices.Count == 2),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessAsync_UnknownRoutingKey_RejectsWithoutDispatch()
    {
        var act = () => _processor.ProcessAsync("exam.import.unknown.v1", Utf8("{}"));

        await act.Should().ThrowAsync<ExamImportEventContractException>()
            .WithMessage("*routing key*");
        VerifyNoDispatch();
    }

    [Fact]
    public async Task ProcessAsync_MalformedJson_RejectsWithoutDispatch()
    {
        var act = () => _processor.ProcessAsync(
            ExamImportAiContract.ProgressRoutingKey,
            Utf8("{not-json"));

        await act.Should().ThrowAsync<JsonException>();
        VerifyNoDispatch();
    }

    [Fact]
    public async Task ProcessAsync_EmptyBody_RejectsWithoutDispatch()
    {
        var act = () => _processor.ProcessAsync(
            ExamImportAiContract.ProgressRoutingKey,
            ReadOnlyMemory<byte>.Empty);

        await act.Should().ThrowAsync<JsonException>()
            .WithMessage("*body is empty*");
        VerifyNoDispatch();
    }

    [Fact]
    public async Task ProcessAsync_PascalCaseLegacyFields_AreRejectedByCaseSensitiveV1Validation()
    {
        var body = Utf8($$"""
            {
              "SchemaVersion": 1,
              "EventId": "{{Guid.NewGuid()}}",
              "JobId": "{{Guid.NewGuid()}}",
              "DocumentId": "{{Guid.NewGuid()}}",
              "OccurredAt": "2026-08-26T04:05:06Z",
              "Stage": "extracting",
              "ProgressPercent": 45
            }
            """);
        var validatingProcessor = CreateValidatingProcessor();

        var act = () => validatingProcessor.ProcessAsync(
            ExamImportAiContract.ProgressRoutingKey,
            body);

        await act.Should().ThrowAsync<ExamImportEventContractException>()
            .WithMessage("*required v1 contract fields*");
    }

    [Fact]
    public async Task ProcessAsync_MissingDocumentId_IsRejectedByV1Validation()
    {
        var body = Utf8($$"""
            {
              "schemaVersion": 1,
              "eventId": "{{Guid.NewGuid()}}",
              "jobId": "{{Guid.NewGuid()}}",
              "occurredAt": "2026-08-26T04:05:06Z",
              "stage": "extracting",
              "progressPercent": 45
            }
            """);
        var validatingProcessor = CreateValidatingProcessor();

        var act = () => validatingProcessor.ProcessAsync(
            ExamImportAiContract.ProgressRoutingKey,
            body);

        await act.Should().ThrowAsync<ExamImportEventContractException>()
            .WithMessage("*required v1 contract fields*");
    }

    private void VerifyNoDispatch()
    {
        _eventServiceMock.Verify(service => service.HandleProgressEventAsync(
            It.IsAny<ExamImportProgressEvent>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _eventServiceMock.Verify(service => service.HandleCompletedEventAsync(
            It.IsAny<ExamImportCompletedEvent>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _eventServiceMock.Verify(service => service.HandleFailedEventAsync(
            It.IsAny<ExamImportFailedEvent>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _eventServiceMock.Verify(service => service.HandleQuestionEditCompletedEventAsync(
            It.IsAny<QuestionEditCompletedEvent>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _eventServiceMock.Verify(service => service.HandleQuestionEditFailedEventAsync(
            It.IsAny<QuestionEditFailedEvent>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    private static ExamImportEventMessageProcessor CreateValidatingProcessor()
    {
        var eventService = AssignmentServiceFactory.Create(
            Mock.Of<ICurrentUser>(),
            Mock.Of<IUserRepository>(),
            Mock.Of<IAssignmentRepository>(),
            examImportJobRepository: Mock.Of<IExamImportJobRepository>(),
            unitOfWork: Mock.Of<IUnitOfWork>(),
            objectStorageService: Mock.Of<IObjectStorageService>(),
            storageOptions: Microsoft.Extensions.Options.Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" }),
            logger: Mock.Of<ILogger<AssignmentService>>(),
            processedEventRepository: Mock.Of<IProcessedEventRepository>());
        return new ExamImportEventMessageProcessor(eventService);
    }

    private static ReadOnlyMemory<byte> Utf8(string value)
        => Encoding.UTF8.GetBytes(value);
}
