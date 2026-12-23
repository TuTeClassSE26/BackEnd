using Microsoft.Extensions.Logging;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    /// <summary>
    /// S3 signed GET URLs are capped at one hour by <see cref="IObjectStorageService"/>.
    /// </summary>
    private static readonly TimeSpan MaxPresignedUrlExpiry = TimeSpan.FromHours(1);

    private static TimeSpan ClampPresignExpiry(TimeSpan requested)
    {
        if (requested <= TimeSpan.Zero)
        {
            return TimeSpan.FromMinutes(15);
        }

        return requested > MaxPresignedUrlExpiry ? MaxPresignedUrlExpiry : requested;
    }

    private static TimeSpan ResolveAttemptPresignExpiry(int? durationMinutes)
    {
        var requestedMinutes = Math.Max(durationMinutes ?? 60, 15) + 30;
        return ClampPresignExpiry(TimeSpan.FromMinutes(requestedMinutes));
    }

    private async Task EnqueueDocumentPreviewAsync(
        string bucket,
        string sourceKey,
        string aggregateId,
        CancellationToken cancellationToken)
    {
        if (!ExamImportStorageKeyHelper.TryBuildSiblingPreviewKey(sourceKey, out var previewKey))
        {
            return;
        }

        var messageId = Guid.NewGuid();
        var command = new DocumentPreviewAiCommand(
            SchemaVersion: DocumentPreviewAiContract.SchemaVersion,
            MessageId: messageId,
            JobId: messageId,
            JobType: DocumentPreviewAiContract.JobType,
            CorrelationId: aggregateId,
            RequestedAt: DateTime.UtcNow,
            Bucket: bucket,
            SourceKey: sourceKey,
            PreviewKey: previewKey);

        await outboxRepository.AddAsync(new OutboxMessage
        {
            Id = messageId,
            EventType = DocumentPreviewAiContract.EventType,
            AggregateId = aggregateId,
            Payload = DocumentPreviewAiContract.Serialize(command),
            Status = OutboxMessageStatus.Pending,
            CreatedAt = DateTime.UtcNow
        }, cancellationToken);
    }

    private async Task<string?> PresignIfExistsAsync(
        string bucket,
        string objectKey,
        TimeSpan expiry,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(bucket) || string.IsNullOrWhiteSpace(objectKey))
        {
            return null;
        }

        try
        {
            if (!await objectStorageService.ExistsAsync(bucket, objectKey, cancellationToken))
            {
                return null;
            }

            return await objectStorageService.GetPresignedUrlAsync(
                bucket,
                objectKey,
                ClampPresignExpiry(expiry),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not presign object key {ObjectKey}", objectKey);
            return null;
        }
    }
}
