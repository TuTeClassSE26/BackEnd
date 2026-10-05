using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.BackgroundServices;
using TuteClass.Infrastructure.Messaging;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.UnitTests.Infrastructure.BackgroundServices;

public sealed class OutboxProcessorTests
{
    private readonly Mock<IOutboxRepository> _outboxRepository = new();
    private readonly Mock<IExamImportJobRepository> _jobRepository = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IRabbitMqPublisher> _publisher = new();
    private readonly Mock<IEssayGradingAiClient> _essayGradingAiClient = new();
    private readonly Mock<ILogger<OutboxProcessor>> _logger = new();
    private readonly RabbitMqOptions _options = new()
    {
        CommandExchangeName = "test.commands",
        CommandRoutingKey = "exam.import.requested.v1",
        OutboxBatchSize = 10,
        OutboxClaimLeaseSeconds = 60,
        OutboxMaxRetryCount = 3,
        OutboxRetryDelaySeconds = 5
    };

    [Fact]
    public async Task ProcessBatchAsync_ConfirmedPublish_PersistsPublishedWithStableIdentity()
    {
        var message = CreateMessage();
        SetupSingleClaim(message);
        var transaction = SetupSuccessfulPersistence();
        _publisher
            .Setup(p => p.PublishWithConfirmAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var processor = CreateProcessor();

        var processed = await processor.ProcessBatchAsync();

        processed.Should().Be(1);
        message.Status.Should().Be(OutboxMessageStatus.Published);
        message.PublishedAt.Should().NotBeNull();
        message.ClaimId.Should().BeNull();
        _publisher.Verify(p => p.PublishWithConfirmAsync(
            _options.CommandExchangeName,
            _options.CommandRoutingKey,
            message.EventType,
            message.Payload,
            message.Id,
            message.AggregateId,
            It.IsAny<CancellationToken>()), Times.Once);
        _outboxRepository.Verify(r => r.Update(message), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        transaction.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessBatchAsync_QuestionEditRequested_UsesQuestionEditRoutingKey()
    {
        var message = CreateMessage(eventType: QuestionEditAiContract.EventType);
        SetupSingleClaim(message);
        SetupSuccessfulPersistence();
        _publisher
            .Setup(p => p.PublishWithConfirmAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var processor = CreateProcessor();

        await processor.ProcessBatchAsync();

        _publisher.Verify(p => p.PublishWithConfirmAsync(
            _options.CommandExchangeName,
            QuestionEditAiContract.RequestedRoutingKey,
            message.EventType,
            message.Payload,
            message.Id,
            message.AggregateId,
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessBatchAsync_DocumentPreviewRequested_UsesDocumentPreviewRoutingKey()
    {
        var message = CreateMessage(eventType: DocumentPreviewAiContract.EventType);
        SetupSingleClaim(message);
        SetupSuccessfulPersistence();
        _publisher
            .Setup(p => p.PublishWithConfirmAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var processor = CreateProcessor();

        await processor.ProcessBatchAsync();

        _publisher.Verify(p => p.PublishWithConfirmAsync(
            _options.CommandExchangeName,
            DocumentPreviewAiContract.RequestedRoutingKey,
            message.EventType,
            message.Payload,
            message.Id,
            message.AggregateId,
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessBatchAsync_PublishConfirmedButPersistenceFails_RollsBackAndReplayKeepsIdentity()
    {
        var messageId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var payload = "{\"messageId\":\"stable\"}";
        var firstAttempt = CreateMessage(messageId, jobId, payload);
        var replayAttempt = CreateMessage(messageId, jobId, payload);
        var claimCall = 0;
        _outboxRepository
            .Setup(r => r.ClaimPendingMessagesAsync(
                It.IsAny<Guid>(),
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<int>(),
                It.IsAny<CancellationToken>()))
            .Returns((Guid claimId, DateTime _, DateTime expiresAt, int _, CancellationToken _) =>
            {
                var message = claimCall++ == 0 ? firstAttempt : replayAttempt;
                SetClaim(message, claimId, expiresAt);
                return Task.FromResult<IReadOnlyList<OutboxMessage>>([message]);
            });

        var firstTransaction = CreateTransactionMock();
        var secondTransaction = CreateTransactionMock();
        _unitOfWork
            .SetupSequence(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(firstTransaction.Object)
            .ReturnsAsync(secondTransaction.Object);
        _unitOfWork
            .SetupSequence(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database write failed"))
            .ReturnsAsync(1);

        var publishedIdentities = new List<(Guid MessageId, string CorrelationId, string Payload)>();
        _publisher
            .Setup(p => p.PublishWithConfirmAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Callback((string _, string _, string _, string sentPayload, Guid sentMessageId, string correlationId, CancellationToken _) =>
                publishedIdentities.Add((sentMessageId, correlationId, sentPayload)))
            .Returns(Task.CompletedTask);
        var processor = CreateProcessor();

        var firstAct = () => processor.ProcessBatchAsync();
        await firstAct.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("database write failed");
        var replayCount = await processor.ProcessBatchAsync();

        replayCount.Should().Be(1);
        publishedIdentities.Should().HaveCount(2);
        publishedIdentities.Should().OnlyContain(x =>
            x.MessageId == messageId &&
            x.CorrelationId == jobId.ToString() &&
            x.Payload == payload);
        firstTransaction.Verify(t => t.RollbackAsync(CancellationToken.None), Times.Once);
        firstTransaction.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        secondTransaction.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        replayAttempt.Status.Should().Be(OutboxMessageStatus.Published);
    }

    [Fact]
    public async Task ProcessBatchAsync_RetryLimitReached_FailsOutboxAndQueuedJobInSameOutcome()
    {
        var jobId = Guid.NewGuid();
        var message = CreateMessage(jobId: jobId, retryCount: _options.OutboxMaxRetryCount - 1);
        var job = new ExamImportJob { JobId = jobId, Status = ExamImportStatus.Queued };
        SetupSingleClaim(message);
        var transaction = SetupSuccessfulPersistence();
        _publisher
            .Setup(p => p.PublishWithConfirmAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnroutableRabbitMqMessageException(312, "NO_ROUTE"));
        _jobRepository
            .Setup(r => r.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        var processor = CreateProcessor();

        await processor.ProcessBatchAsync();

        message.Status.Should().Be(OutboxMessageStatus.Failed);
        message.RetryCount.Should().Be(_options.OutboxMaxRetryCount);
        message.LastError.Should().Be("RABBITMQ_UNROUTABLE");
        message.NextRetryAt.Should().BeNull();
        job.Status.Should().Be(ExamImportStatus.Failed);
        job.ErrorCode.Should().Be(ExamImportErrorSanitizer.DispatchFailureCode);
        job.ErrorMessage.Should().Be(ExamImportErrorSanitizer.DispatchFailureMessage);
        _outboxRepository.Verify(r => r.Update(message), Times.Once);
        _jobRepository.Verify(r => r.Update(job), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        transaction.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessBatchAsync_TransientFailureBelowLimit_SchedulesRetryWithoutFailingJob()
    {
        var message = CreateMessage(retryCount: 0);
        SetupSingleClaim(message);
        SetupSuccessfulPersistence();
        _publisher
            .Setup(p => p.PublishWithConfirmAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("broker unavailable"));
        var processor = CreateProcessor();

        await processor.ProcessBatchAsync();

        message.Status.Should().Be(OutboxMessageStatus.Pending);
        message.RetryCount.Should().Be(1);
        message.LastError.Should().Be("RABBITMQ_PUBLISH_FAILED");
        message.NextRetryAt.Should().NotBeNull();
        _jobRepository.Verify(r => r.GetByIdAsync(
            It.IsAny<Guid>(),
            It.IsAny<bool>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _jobRepository.Verify(r => r.Update(It.IsAny<ExamImportJob>()), Times.Never);
    }

    private OutboxProcessor CreateProcessor()
        => new(
            _outboxRepository.Object,
            _jobRepository.Object,
            _unitOfWork.Object,
            _publisher.Object,
            _essayGradingAiClient.Object,
            Options.Create(_options),
            _logger.Object);

    private void SetupSingleClaim(OutboxMessage message)
    {
        _outboxRepository
            .Setup(r => r.ClaimPendingMessagesAsync(
                It.IsAny<Guid>(),
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<int>(),
                It.IsAny<CancellationToken>()))
            .Returns((Guid claimId, DateTime _, DateTime expiresAt, int _, CancellationToken _) =>
            {
                SetClaim(message, claimId, expiresAt);
                return Task.FromResult<IReadOnlyList<OutboxMessage>>([message]);
            });
    }

    private Mock<IApplicationTransaction> SetupSuccessfulPersistence()
    {
        var transaction = CreateTransactionMock();
        _unitOfWork
            .Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction.Object);
        _unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        return transaction;
    }

    private static Mock<IApplicationTransaction> CreateTransactionMock()
    {
        var transaction = new Mock<IApplicationTransaction>();
        transaction.Setup(t => t.DisposeAsync()).Returns(ValueTask.CompletedTask);
        return transaction;
    }

    private static void SetClaim(OutboxMessage message, Guid claimId, DateTime expiresAt)
    {
        message.Status = OutboxMessageStatus.Publishing;
        message.ClaimId = claimId;
        message.ClaimExpiresAt = expiresAt;
    }

    private static OutboxMessage CreateMessage(
        Guid? messageId = null,
        Guid? jobId = null,
        string payload = "{}",
        int retryCount = 0,
        string eventType = "ExamImport.ProcessRequested")
        => new()
        {
            Id = messageId ?? Guid.NewGuid(),
            AggregateId = (jobId ?? Guid.NewGuid()).ToString(),
            EventType = eventType,
            Payload = payload,
            Status = OutboxMessageStatus.Pending,
            RetryCount = retryCount,
            CreatedAt = DateTime.UtcNow
        };
}
