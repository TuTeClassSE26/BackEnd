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
    private static readonly ChatPinActionInputValidator PinActionValidator = new();

    public async Task<ChatPinnedMessageListDto> ListPinnedMessagesAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var userId = await GetRequiredUserIdAsync();
        var access = await RequireReadableConversationAsync(conversationId, userId, cancellationToken);
        var canManage = CanManagePins(access);
        var hiddenIds = await communicationRepository.ListHiddenMessageIdsAsync(
            conversationId,
            userId,
            cancellationToken);
        var pins = (await communicationRepository.ListActivePinsAsync(conversationId, cancellationToken) ?? [])
            .Where(pin => pin.Message is not null)
            .ToList();
        var directory = await communicationRepository.GetUserDirectoryAsync(
            pins.Select(pin => pin.Message.SenderUserId).Distinct().ToList(),
            cancellationToken);

        var items = new List<ChatPinnedMessageDto>();
        foreach (var pin in pins)
        {
            var mapped = MapPin(pin, directory, hiddenIds, access.Periods, canManage);
            if (mapped is not null)
            {
                items.Add(mapped);
            }
        }

        return new ChatPinnedMessageListDto(items, ChatPinRules.MaxPinsPerConversation, canManage);
    }

    public async Task<ChatPinnedMessageDto> PinMessageAsync(
        ChatMessageActionInput input,
        CancellationToken cancellationToken = default)
    {
        await MessageActionValidator.ValidateAndThrowAppAsync(input, cancellationToken);
        var user = await GetRequiredUserAsync(cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var conversation = await communicationRepository.GetConversationForUpdateAsync(
            input.ConversationId,
            cancellationToken)
            ?? throw new NotFoundException("Chat conversation", input.ConversationId);
        var access = await RequireSendableConversationAsync(conversation, user, cancellationToken);
        var message = await communicationRepository.GetMessageForUpdateAsync(
            conversation.ConversationId,
            input.MessageId,
            cancellationToken)
            ?? throw new NotFoundException("Chat message", input.MessageId);
        EnsurePinnable(message, access, user.UserId);

        var hiddenIds = await communicationRepository.ListHiddenMessageIdsAsync(
            conversation.ConversationId,
            user.UserId,
            cancellationToken);
        if (hiddenIds.Contains(message.MessageId))
        {
            throw new NotFoundException("Chat message", input.MessageId);
        }

        var existing = await communicationRepository.GetActivePinByMessageAsync(
            conversation.ConversationId,
            message.MessageId,
            cancellationToken);
        if (existing is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            return MapManagedPin(existing, hiddenIds, access);
        }

        var activePins = await communicationRepository.ListActivePinsAsync(
            conversation.ConversationId,
            cancellationToken) ?? [];
        if (activePins.Count >= ChatPinRules.MaxPinsPerConversation)
        {
            throw new ConflictException(
                "Chỉ được ghim tối đa 3 tin nhắn. Hãy bỏ ghim một tin trước.",
                "Chat.PinLimitReached");
        }

        var usedSlots = activePins.Select(pin => pin.Slot).ToHashSet();
        var slot = Enumerable.Range(
                ChatPinRules.MinSlot,
                ChatPinRules.MaxSlot - ChatPinRules.MinSlot + 1)
            .First(value => !usedSlots.Contains(value));
        var pin = new ChatMessagePin
        {
            ConversationId = conversation.ConversationId,
            MessageId = message.MessageId,
            Slot = slot,
            PinnedByUserId = user.UserId,
            PinnedAt = dateTime.UtcNow,
            Message = message
        };
        await communicationRepository.AddPinAsync(pin, cancellationToken);
        await EnqueuePinChangedAsync(
            conversation.ConversationId,
            message.MessageId,
            ChatOutboxEventTypes.MessagePinned,
            access,
            cancellationToken);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConflictException exception) when (exception.Code is "Chat.DuplicatePin")
        {
            unitOfWork.ClearTrackedChanges();
            var raced = await communicationRepository.GetActivePinByMessageAsync(
                conversation.ConversationId,
                message.MessageId,
                cancellationToken);
            if (raced is null)
            {
                throw new ConflictException("This message is already pinned.", "Chat.DuplicatePin");
            }

            await transaction.CommitAsync(cancellationToken);
            return MapManagedPin(raced, hiddenIds, access);
        }
        catch (ConflictException exception) when (exception.Code is "Chat.PinLimitReached")
        {
            throw new ConflictException(
                "Chỉ được ghim tối đa 3 tin nhắn. Hãy bỏ ghim một tin trước.",
                "Chat.PinLimitReached");
        }

        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation(
            "Chat message pinned; UserId={UserId}, ConversationId={ConversationId}, MessageId={MessageId}, PinId={PinId}",
            user.UserId,
            conversation.ConversationId,
            message.MessageId,
            pin.MessagePinId);
        return MapManagedPin(pin, hiddenIds, access);
    }

    public async Task UnpinMessageAsync(
        ChatPinActionInput input,
        CancellationToken cancellationToken = default)
    {
        await PinActionValidator.ValidateAndThrowAppAsync(input, cancellationToken);
        var user = await GetRequiredUserAsync(cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var conversation = await communicationRepository.GetConversationForUpdateAsync(
            input.ConversationId,
            cancellationToken)
            ?? throw new NotFoundException("Chat conversation", input.ConversationId);
        var access = await RequireSendableConversationAsync(conversation, user, cancellationToken);
        var pin = await communicationRepository.GetPinByIdAsync(
            conversation.ConversationId,
            input.PinId,
            cancellationToken)
            ?? throw new NotFoundException("Chat pin", input.PinId);

        if (pin.IsDeleted)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        MarkUnpinned(pin, user.UserId);
        await EnqueuePinChangedAsync(
            conversation.ConversationId,
            pin.MessageId,
            ChatOutboxEventTypes.MessageUnpinned,
            access,
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation(
            "Chat message unpinned; UserId={UserId}, ConversationId={ConversationId}, PinId={PinId}",
            user.UserId,
            conversation.ConversationId,
            pin.MessagePinId);
    }

    private async Task UnpinActiveForMessageAsync(
        Guid conversationId,
        Guid messageId,
        Guid actorUserId,
        ConversationAccess access,
        CancellationToken cancellationToken)
    {
        var pin = await communicationRepository.GetActivePinByMessageAsync(
            conversationId,
            messageId,
            cancellationToken);
        if (pin is null)
        {
            return;
        }

        MarkUnpinned(pin, actorUserId);
        await EnqueuePinChangedAsync(
            conversationId,
            messageId,
            ChatOutboxEventTypes.MessageUnpinned,
            access,
            cancellationToken);
    }

    private void MarkUnpinned(ChatMessagePin pin, Guid actorUserId)
    {
        pin.IsDeleted = true;
        pin.UnpinnedAt = dateTime.UtcNow;
        pin.UnpinnedByUserId = actorUserId;
    }

    private Task EnqueuePinChangedAsync(
        Guid conversationId,
        Guid messageId,
        string eventType,
        ConversationAccess access,
        CancellationToken cancellationToken)
    {
        var recipients = access.AllPeriods
            .GroupBy(period => period.UserId)
            .Where(group => ChatMembershipRules.CanRead(group))
            .Select(group => group.Key)
            .ToList();
        var change = eventType == ChatOutboxEventTypes.MessagePinned ? "pin" : "unpin";
        return EnqueueOutboxAsync(
            conversationId,
            eventType,
            $"chat:{change}:{conversationId}:{messageId:D}:{dateTime.UtcNow.Ticks}",
            recipients,
            cancellationToken,
            messageId: messageId);
    }

    private static bool CanManagePins(ConversationAccess access)
        => ChatMembershipRules.HasOpenPeriod(access.Periods)
            && ChatMembershipRules.ClassAllowsSend(access.ClassContext.Status);

    private static void EnsurePinnable(ChatMessage message, ConversationAccess access, Guid userId)
    {
        if (message.RetractedAt is not null
            || message.Kind != ChatMessageKind.User.ToString()
            || !ChatMembershipRules.IsSequenceVisible(access.Periods, message.Sequence))
        {
            throw new NotFoundException("Chat message", message.MessageId);
        }

        _ = userId;
    }

    private ChatPinnedMessageDto MapManagedPin(
        ChatMessagePin pin,
        IReadOnlySet<Guid> hiddenIds,
        ConversationAccess access)
    {
        var directory = pin.Message.Sender is { } sender
            ? new Dictionary<Guid, (string FullName, string RoleName)>
            {
                [pin.Message.SenderUserId] = (sender.FullName, sender.Role?.RoleName ?? RoleNames.Student)
            }
            : new Dictionary<Guid, (string FullName, string RoleName)>();
        return MapPin(pin, directory, hiddenIds, access.Periods, canManage: true)
            ?? new ChatPinnedMessageDto(
                pin.MessagePinId,
                null,
                null,
                "Tin nhắn bạn đã xóa",
                null,
                pin.PinnedAt,
                true,
                true);
    }

    private static ChatPinnedMessageDto? MapPin(
        ChatMessagePin pin,
        IReadOnlyDictionary<Guid, (string FullName, string RoleName)> directory,
        IReadOnlySet<Guid> hiddenIds,
        IReadOnlyList<ChatMembershipPeriod> periods,
        bool canManage)
    {
        var message = pin.Message;
        if (message.RetractedAt is not null
            || !ChatMembershipRules.IsSequenceVisible(periods, message.Sequence))
        {
            return null;
        }

        if (hiddenIds.Contains(message.MessageId))
        {
            return canManage
                ? new ChatPinnedMessageDto(
                    pin.MessagePinId,
                    null,
                    null,
                    "Tin nhắn bạn đã xóa",
                    null,
                    pin.PinnedAt,
                    true,
                    true)
                : null;
        }

        var senderName = message.Sender?.FullName;
        if (directory.TryGetValue(message.SenderUserId, out var info))
        {
            senderName ??= info.FullName;
        }

        var preview = TruncateSnippet(message.Text);
        var mediaLabel = MediaLabel(message.Attachments);
        if (TryGetPrimaryHttpUrl(message.Text, out var url))
        {
            mediaLabel = "Link";
            preview = url;
        }

        return new ChatPinnedMessageDto(
            pin.MessagePinId,
            message.MessageId,
            senderName,
            preview,
            mediaLabel,
            pin.PinnedAt,
            canManage,
            false);
    }

    private static bool TryGetPrimaryHttpUrl(string? text, out string url)
    {
        url = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        if (trimmed.Contains(' ', StringComparison.Ordinal)
            || trimmed.Contains('\n', StringComparison.Ordinal)
            || trimmed.Contains('\t', StringComparison.Ordinal))
        {
            return false;
        }

        if (!trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            && !trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        url = trimmed;
        return true;
    }
}
