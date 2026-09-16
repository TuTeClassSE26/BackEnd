using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Communication.Models;
using TuteClass.Application.Services.Communication.Validators;
using TuteClass.Domain.Entities.Communication;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Communication;

public sealed partial class CommunicationService
{
    public async Task<ChatAttachmentDto> UploadAttachmentAsync(
        UploadChatAttachmentInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input.Content);
        var user = await GetRequiredUserAsync(cancellationToken);
        var conversation = await communicationRepository.GetConversationByIdAsync(
            input.ConversationId,
            cancellationToken)
            ?? throw new NotFoundException("Chat conversation", input.ConversationId);

        await RequireSendableConversationAsync(conversation, user, cancellationToken);

        if (input.SizeBytes <= 0)
        {
            throw new UnsupportedMediaTypeException("Empty files are not allowed.");
        }

        if (input.SizeBytes > ChatAttachmentRules.MaxDocumentBytes)
        {
            throw new PayloadTooLargeException("File exceeds the 20 MiB limit.");
        }

        var pending = await communicationRepository.ListUnattachedByUploaderAsync(
            conversation.ConversationId,
            user.UserId,
            cancellationToken);
        if (pending.Count >= ChatAttachmentRules.MaxAttachmentsPerMessage)
        {
            throw new PayloadTooLargeException("A message can include at most 5 files.");
        }

        if (pending.Sum(item => item.SizeBytes) + input.SizeBytes > ChatAttachmentRules.MaxMessageTotalBytes)
        {
            throw new PayloadTooLargeException("Attachments in a message cannot exceed 40 MiB.");
        }

        await using var buffer = new MemoryStream(checked((int)input.SizeBytes));
        await input.Content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length != input.SizeBytes && input.SizeBytes > 0)
        {
            // Prefer the actual copied size when the client-reported length is approximate.
        }

        var bytes = buffer.ToArray();
        var fileName = Path.GetFileName(input.FileName);
        ChatInspectedFile inspected;
        try
        {
            inspected = chatFileInspector.Inspect(fileName, input.ContentType, bytes, bytes.LongLength);
        }
        catch (UnsupportedMediaTypeException)
        {
            throw;
        }
        catch (PayloadTooLargeException)
        {
            throw;
        }

        var storage = chatStorageOptions.Value;
        if (string.IsNullOrWhiteSpace(storage.BucketName))
        {
            throw new InvalidOperationException("ChatStorage:BucketName is required.");
        }

        var attachmentId = Guid.NewGuid();
        var objectKey = BuildObjectKey(storage.KeyPrefix, conversation.ConversationId, attachmentId, inspected.Extension);
        var sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var ttlHours = storage.TemporaryUploadTtlHours > 0 ? storage.TemporaryUploadTtlHours : 24;
        var now = dateTime.UtcNow;

        buffer.Position = 0;
        try
        {
            await chatAttachmentStorage.PutAsync(
                storage.BucketName,
                objectKey,
                buffer,
                inspected.ContentType,
                cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Chat attachment upload to storage failed; ConversationId={ConversationId}",
                conversation.ConversationId);
            throw;
        }

        var attachment = new ChatAttachment
        {
            AttachmentId = attachmentId,
            ConversationId = conversation.ConversationId,
            UploadedByUserId = user.UserId,
            BucketName = storage.BucketName,
            StorageRegion = string.IsNullOrWhiteSpace(storage.Region) ? "ap-southeast-1" : storage.Region,
            ObjectKey = objectKey,
            Sha256 = sha256,
            OriginalFileName = fileName,
            MediaKind = inspected.MediaKind,
            ContentType = inspected.ContentType,
            SizeBytes = bytes.LongLength,
            Width = inspected.Width,
            Height = inspected.Height,
            DurationMs = inspected.DurationMs,
            Status = ChatAttachmentStatus.Ready,
            ExpiresAt = now.AddHours(ttlHours)
        };

        await communicationRepository.AddAttachmentAsync(attachment, cancellationToken);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await chatAttachmentStorage.DeleteAsync(storage.BucketName, objectKey, CancellationToken.None);
            throw;
        }

        logger.LogInformation(
            "Chat attachment uploaded; UserId={UserId}, ConversationId={ConversationId}, AttachmentId={AttachmentId}, Status={Status}",
            user.UserId,
            conversation.ConversationId,
            attachment.AttachmentId,
            attachment.Status);

        return MapAttachment(attachment);
    }

    public async Task<ChatAttachmentDto> GetAttachmentAsync(
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        var userId = await GetRequiredUserIdAsync();
        var attachment = await communicationRepository.GetAttachmentByIdAsync(attachmentId, cancellationToken)
            ?? throw new NotFoundException("Chat attachment", attachmentId);

        await EnsureCanAccessAttachmentMetadataAsync(attachment, userId, cancellationToken);
        return MapAttachment(attachment);
    }

    public async Task<ChatAttachmentListDto> ListAttachmentsAsync(
        ListChatAttachmentsInput input,
        CancellationToken cancellationToken = default)
    {
        await listAttachmentsValidator.ValidateAndThrowAppAsync(input, cancellationToken);
        var userId = await GetRequiredUserIdAsync();
        var access = await RequireReadableConversationAsync(input.ConversationId, userId, cancellationToken);
        var limit = input.Limit ?? ListChatAttachmentsInputValidator.DefaultLimit;
        var kinds = string.Equals(input.MediaKind, ListChatAttachmentsInputValidator.FileKind, StringComparison.OrdinalIgnoreCase)
            ? new[] { ChatMediaKind.Document, ChatMediaKind.Archive, ChatMediaKind.Audio }
            : [ChatMediaKind.Image];

        var raw = await communicationRepository.ListAttachedAsync(
            input.ConversationId,
            kinds,
            input.BeforeSequence,
            limit,
            userId,
            cancellationToken);

        var visible = raw
            .Where(item => item.Message is not null
                && ChatMembershipRules.IsSequenceVisible(access.Periods, item.Message.Sequence))
            .ToList();

        var directory = await communicationRepository.GetUserDirectoryAsync(
            visible.Select(item => item.Message!.SenderUserId).Distinct().ToList(),
            cancellationToken);

        var items = visible.Select(item => MapAttachmentListItem(item, directory)).ToList();
        var hasMore = raw.Count == limit;
        long? nextBefore = hasMore && items.Count > 0
            ? items[^1].Sequence
            : null;

        logger.LogInformation(
            "Chat attachments listed; UserId={UserId}, ConversationId={ConversationId}, Kind={Kind}, Count={Count}",
            userId,
            input.ConversationId,
            input.MediaKind,
            items.Count);

        return new ChatAttachmentListDto(items, hasMore, nextBefore);
    }

    private static ChatAttachmentListItemDto MapAttachmentListItem(
        ChatAttachment attachment,
        IReadOnlyDictionary<Guid, (string FullName, string RoleName)> directory)
    {
        var message = attachment.Message!;
        directory.TryGetValue(message.SenderUserId, out var sender);
        return new ChatAttachmentListItemDto(
            attachment.AttachmentId,
            attachment.ConversationId,
            message.MessageId,
            attachment.OriginalFileName,
            attachment.MediaKind,
            attachment.ContentType,
            attachment.SizeBytes,
            attachment.Width,
            attachment.Height,
            attachment.Status,
            message.SentAt,
            message.Sequence,
            sender.FullName ?? string.Empty,
            attachment.DurationMs);
    }

    public async Task<ChatAttachmentContentResult> OpenAttachmentContentAsync(
        Guid attachmentId,
        long? rangeStart,
        long? rangeEnd,
        CancellationToken cancellationToken = default)
    {
        var userId = await GetRequiredUserIdAsync();
        var attachment = await communicationRepository.GetAttachmentByIdAsync(attachmentId, cancellationToken)
            ?? throw new NotFoundException("Chat attachment", attachmentId);

        if (!string.Equals(attachment.Status, ChatAttachmentStatus.Attached, StringComparison.Ordinal)
            || attachment.Message is null
            || attachment.Message.RetractedAt is not null)
        {
            throw new NotFoundException("Chat attachment", attachmentId);
        }

        var access = await RequireReadableConversationAsync(attachment.ConversationId, userId, cancellationToken);
        if (!ChatMembershipRules.IsSequenceVisible(access.Periods, attachment.Message.Sequence))
        {
            throw new NotFoundException("Chat attachment", attachmentId);
        }

        var hiddenIds = await communicationRepository.ListHiddenMessageIdsAsync(
            attachment.ConversationId,
            userId,
            cancellationToken);
        if (hiddenIds.Contains(attachment.Message.MessageId))
        {
            throw new NotFoundException("Chat attachment", attachmentId);
        }

        if (rangeStart is < 0 || rangeEnd is < 0 || (rangeStart.HasValue && rangeEnd.HasValue && rangeEnd < rangeStart))
        {
            throw new RangeNotSatisfiableException();
        }

        var read = await chatAttachmentStorage.OpenReadAsync(
            attachment.BucketName,
            attachment.ObjectKey,
            rangeStart,
            rangeEnd,
            cancellationToken);
        if (read is null)
        {
            throw new NotFoundException("Chat attachment", attachmentId);
        }

        var isPartial = rangeStart.HasValue
            || read.RangeStart > 0
            || read.RangeEnd < read.TotalLength - 1;

        return new ChatAttachmentContentResult(
            read.Stream,
            attachment.ContentType,
            attachment.OriginalFileName,
            attachment.MediaKind,
            read.TotalLength,
            read.RangeStart,
            read.RangeEnd,
            isPartial);
    }

    public async Task CleanupExpiredChatAttachmentsAsync(CancellationToken cancellationToken = default)
    {
        var expired = await communicationRepository.ListExpiredUnattachedAsync(dateTime.UtcNow, 50, cancellationToken);
        foreach (var attachment in expired)
        {
            if (string.Equals(attachment.Status, ChatAttachmentStatus.Attached, StringComparison.Ordinal)
                || attachment.MessageId is not null)
            {
                continue;
            }

            try
            {
                await chatAttachmentStorage.DeleteAsync(
                    attachment.BucketName,
                    attachment.ObjectKey,
                    cancellationToken);
                attachment.Status = ChatAttachmentStatus.Expired;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    exception,
                    "Chat attachment cleanup failed; AttachmentId={AttachmentId}",
                    attachment.AttachmentId);
            }
        }

        if (expired.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task AttachReadyFilesAsync(
        Guid conversationId,
        ChatMessage message,
        Guid uploaderUserId,
        IReadOnlyList<Guid> attachmentIds,
        CancellationToken cancellationToken)
    {
        if (attachmentIds.Count == 0)
        {
            return;
        }

        if (attachmentIds.Count > ChatAttachmentRules.MaxAttachmentsPerMessage)
        {
            throw new PayloadTooLargeException("A message can include at most 5 files.");
        }

        var attachments = await communicationRepository.GetAttachmentsByIdsForUpdateAsync(
            attachmentIds,
            cancellationToken);
        if (attachments.Count != attachmentIds.Count)
        {
            throw new NotFoundException("Chat attachment", attachmentIds[0]);
        }

        long totalBytes = 0;
        foreach (var attachment in attachments.OrderBy(item => item.OriginalFileName).ThenBy(item => item.AttachmentId))
        {
            if (attachment.ConversationId != conversationId
                || attachment.UploadedByUserId != uploaderUserId
                || attachment.MessageId is not null
                || !string.Equals(attachment.Status, ChatAttachmentStatus.Ready, StringComparison.Ordinal))
            {
                throw new NotFoundException("Chat attachment", attachment.AttachmentId);
            }

            totalBytes += attachment.SizeBytes;
            attachment.MessageId = message.MessageId;
            attachment.Status = ChatAttachmentStatus.Attached;
            attachment.ExpiresAt = null;
            message.Attachments.Add(attachment);
        }

        if (totalBytes > ChatAttachmentRules.MaxMessageTotalBytes)
        {
            throw new PayloadTooLargeException("Attachments in a message cannot exceed 40 MiB.");
        }
    }

    private async Task EnsureCanAccessAttachmentMetadataAsync(
        ChatAttachment attachment,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (string.Equals(attachment.Status, ChatAttachmentStatus.Attached, StringComparison.Ordinal)
            && attachment.Message is not null)
        {
            var access = await RequireReadableConversationAsync(attachment.ConversationId, userId, cancellationToken);
            if (!ChatMembershipRules.IsSequenceVisible(access.Periods, attachment.Message.Sequence)
                || attachment.Message.RetractedAt is not null)
            {
                throw new NotFoundException("Chat attachment", attachment.AttachmentId);
            }

            var hiddenIds = await communicationRepository.ListHiddenMessageIdsAsync(
                attachment.ConversationId,
                userId,
                cancellationToken);
            if (hiddenIds.Contains(attachment.Message.MessageId))
            {
                throw new NotFoundException("Chat attachment", attachment.AttachmentId);
            }

            return;
        }

        if (attachment.UploadedByUserId != userId
            || string.Equals(attachment.Status, ChatAttachmentStatus.Expired, StringComparison.Ordinal)
            || string.Equals(attachment.Status, ChatAttachmentStatus.Rejected, StringComparison.Ordinal))
        {
            throw new NotFoundException("Chat attachment", attachment.AttachmentId);
        }

        _ = await RequireReadableConversationAsync(attachment.ConversationId, userId, cancellationToken);
    }

    private static string BuildObjectKey(string keyPrefix, Guid conversationId, Guid attachmentId, string extension)
    {
        var prefix = (keyPrefix ?? "chat/").Replace('\\', '/').Trim();
        if (prefix.StartsWith('/'))
        {
            prefix = prefix[1..];
        }

        if (!prefix.EndsWith('/'))
        {
            prefix += "/";
        }

        var ext = extension.StartsWith('.') ? extension : $".{extension}";
        return $"{prefix}{conversationId:D}/{attachmentId:D}/original{ext}";
    }
}
