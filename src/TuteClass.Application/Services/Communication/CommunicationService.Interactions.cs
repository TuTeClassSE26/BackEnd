using FluentValidation;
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
    private static readonly ListChatMessagesAroundInputValidator AroundValidator = new();
    private static readonly ListChatMentionCandidatesInputValidator MentionCandidatesValidator = new();
    private static readonly ChatMessageActionInputValidator MessageActionValidator = new();
    private static readonly SetChatReactionInputValidator SetReactionValidator = new();

    public async Task<ChatMessageListDto> ListMessagesAroundAsync(
        ListChatMessagesAroundInput input,
        CancellationToken cancellationToken = default)
    {
        await AroundValidator.ValidateAndThrowAppAsync(input, cancellationToken);
        var userId = await GetRequiredUserIdAsync();
        var access = await RequireReadableConversationAsync(input.ConversationId, userId, cancellationToken);
        var target = await communicationRepository.GetMessageByIdAsync(
            input.ConversationId,
            input.MessageId,
            cancellationToken)
            ?? throw new NotFoundException("Chat message", input.MessageId);

        var hiddenIds = await communicationRepository.ListHiddenMessageIdsAsync(
            input.ConversationId,
            userId,
            cancellationToken);
        if (hiddenIds.Contains(target.MessageId)
            || !ChatMembershipRules.IsSequenceVisible(access.Periods, target.Sequence))
        {
            throw new NotFoundException("Chat message", input.MessageId);
        }

        var limit = input.Limit ?? ListChatMessagesInputValidator.DefaultLimit;
        var beforeCount = Math.Max(0, limit / 2);
        var afterCount = Math.Max(0, limit - beforeCount - 1);
        var raw = await communicationRepository.ListMessagesAroundAsync(
            input.ConversationId,
            target.Sequence,
            beforeCount,
            afterCount,
            cancellationToken);
        var canSend = ChatMembershipRules.HasOpenPeriod(access.Periods)
            && ChatMembershipRules.ClassAllowsSend(access.ClassContext.Status);
        var pinnedIds = await ListPinnedMessageIdsAsync(input.ConversationId, cancellationToken);
        var visible = raw
            .Where(message =>
                ChatMembershipRules.IsSequenceVisible(access.Periods, message.Sequence)
                && !hiddenIds.Contains(message.MessageId))
            .ToList();
        var directory = await communicationRepository.GetUserDirectoryAsync(
            CollectDirectoryIds(visible),
            cancellationToken);
        var items = visible
            .Select(message => MapMessage(message, directory, userId, canSend, hiddenIds, access.Periods, pinnedIds))
            .ToList();
        return new ChatMessageListDto(items, HasMore: false, NextBeforeSequence: items.Count > 0 ? items[0].Sequence : null);
    }

    public async Task<ChatMentionCandidateListDto> ListMentionCandidatesAsync(
        ListChatMentionCandidatesInput input,
        CancellationToken cancellationToken = default)
    {
        await MentionCandidatesValidator.ValidateAndThrowAppAsync(input, cancellationToken);
        var userId = await GetRequiredUserIdAsync();
        var access = await RequireReadableConversationAsync(input.ConversationId, userId, cancellationToken);
        if (!ChatMembershipRules.HasOpenPeriod(access.Periods))
        {
            return new ChatMentionCandidateListDto([]);
        }

        var eligibleIds = await GetEligibleMentionUserIdsAsync(
            access.Conversation,
            access.ClassContext,
            cancellationToken);
        eligibleIds.Remove(userId);
        var directory = await communicationRepository.GetUserDirectoryAsync(eligibleIds, cancellationToken);
        var query = (input.Query ?? string.Empty).Trim();
        var limit = input.Limit ?? ListChatMentionCandidatesInputValidator.DefaultLimit;
        var items = directory
            .Where(entry => eligibleIds.Contains(entry.Key))
            .Select(entry => new ChatMentionCandidateDto(
                entry.Key,
                entry.Value.FullName,
                string.Equals(entry.Value.RoleName, RoleNames.Teacher, StringComparison.Ordinal)
                    ? RoleNames.Teacher
                    : RoleNames.Student))
            .Where(item =>
                query.Length == 0
                || item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Role == RoleNames.Teacher ? 0 : 1)
            .ThenBy(item => item.DisplayName)
            .Take(limit)
            .ToList();
        return new ChatMentionCandidateListDto(items);
    }

    public async Task RecallMessageAsync(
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

        var hiddenIds = await communicationRepository.ListHiddenMessageIdsAsync(
            conversation.ConversationId,
            user.UserId,
            cancellationToken);
        if (hiddenIds.Contains(message.MessageId)
            || !ChatMembershipRules.IsSequenceVisible(access.Periods, message.Sequence))
        {
            throw new NotFoundException("Chat message", input.MessageId);
        }

        if (message.SenderUserId != user.UserId
            || message.Kind != ChatMessageKind.User.ToString())
        {
            throw new ForbiddenException("You can only recall your own messages.");
        }

        if (message.RetractedAt is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var now = dateTime.UtcNow;
        message.RetractedAt = now;
        message.RetractedByUserId = user.UserId;
        await UnpinActiveForMessageAsync(
            conversation.ConversationId,
            message.MessageId,
            user.UserId,
            access,
            cancellationToken);
        var recipients = access.AllPeriods
            .GroupBy(period => period.UserId)
            .Where(group => ChatMembershipRules.CanRead(group))
            .Select(group => group.Key)
            .ToList();
        await EnqueueOutboxAsync(
            conversation.ConversationId,
            ChatOutboxEventTypes.MessageRecalled,
            $"chat:recall:{conversation.ConversationId}:{message.MessageId:D}",
            recipients,
            cancellationToken,
            messageId: message.MessageId);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation(
            "Chat message recalled; UserId={UserId}, ConversationId={ConversationId}, MessageId={MessageId}",
            user.UserId,
            conversation.ConversationId,
            message.MessageId);
    }

    public async Task HideMessageForMeAsync(
        ChatMessageActionInput input,
        CancellationToken cancellationToken = default)
    {
        await MessageActionValidator.ValidateAndThrowAppAsync(input, cancellationToken);
        var userId = await GetRequiredUserIdAsync();
        var access = await RequireReadableConversationAsync(input.ConversationId, userId, cancellationToken);
        var message = await communicationRepository.GetMessageByIdAsync(
            input.ConversationId,
            input.MessageId,
            cancellationToken)
            ?? throw new NotFoundException("Chat message", input.MessageId);
        if (!ChatMembershipRules.IsSequenceVisible(access.Periods, message.Sequence)
            || message.Kind != ChatMessageKind.User.ToString())
        {
            throw new NotFoundException("Chat message", input.MessageId);
        }

        var existing = await communicationRepository.GetUserStateAsync(message.MessageId, userId, cancellationToken);
        if (existing is not null)
        {
            return;
        }

        await communicationRepository.AddUserStateAsync(
            new ChatMessageUserState
            {
                MessageId = message.MessageId,
                UserId = userId,
                HiddenAt = dateTime.UtcNow
            },
            cancellationToken);
        await EnqueueOutboxAsync(
            input.ConversationId,
            ChatOutboxEventTypes.MessageHiddenForMe,
            $"chat:hide:{input.ConversationId}:{message.MessageId:D}:{userId:D}",
            [userId],
            cancellationToken,
            messageId: message.MessageId);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConflictException exception) when (exception.Code is "Chat.DuplicateUserState")
        {
            return;
        }

        logger.LogInformation(
            "Chat message hidden for user; UserId={UserId}, ConversationId={ConversationId}, MessageId={MessageId}",
            userId,
            input.ConversationId,
            message.MessageId);
    }

    public async Task SetReactionAsync(
        SetChatReactionInput input,
        CancellationToken cancellationToken = default)
    {
        await SetReactionValidator.ValidateAndThrowAppAsync(input, cancellationToken);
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
        EnsureReactable(message, access, user.UserId);
        var hiddenIds = await communicationRepository.ListHiddenMessageIdsAsync(
            conversation.ConversationId,
            user.UserId,
            cancellationToken);
        if (hiddenIds.Contains(message.MessageId))
        {
            throw new NotFoundException("Chat message", input.MessageId);
        }

        var existing = await communicationRepository.GetReactionAsync(message.MessageId, user.UserId, cancellationToken);
        if (existing is not null)
        {
            existing.EmojiCode = input.EmojiCode;
        }
        else
        {
            await communicationRepository.AddReactionAsync(
                new ChatReaction
                {
                    MessageId = message.MessageId,
                    UserId = user.UserId,
                    EmojiCode = input.EmojiCode
                },
                cancellationToken);
        }

        await EnqueueReactionChangedAsync(conversation.ConversationId, message.MessageId, access, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ClearReactionAsync(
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
        EnsureReactable(message, access, user.UserId);
        var hiddenIds = await communicationRepository.ListHiddenMessageIdsAsync(
            conversation.ConversationId,
            user.UserId,
            cancellationToken);
        if (hiddenIds.Contains(message.MessageId))
        {
            throw new NotFoundException("Chat message", input.MessageId);
        }

        var existing = await communicationRepository.GetReactionAsync(message.MessageId, user.UserId, cancellationToken);
        if (existing is not null)
        {
            await communicationRepository.RemoveReactionAsync(existing, cancellationToken);
            await EnqueueReactionChangedAsync(conversation.ConversationId, message.MessageId, access, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static void EnsureReactable(ChatMessage message, ConversationAccess access, Guid userId)
    {
        if (message.RetractedAt is not null
            || message.Kind != ChatMessageKind.User.ToString()
            || !ChatMembershipRules.IsSequenceVisible(access.Periods, message.Sequence))
        {
            throw new NotFoundException("Chat message", message.MessageId);
        }

        _ = userId;
    }

    private Task EnqueueReactionChangedAsync(
        Guid conversationId,
        Guid messageId,
        ConversationAccess access,
        CancellationToken cancellationToken)
    {
        var recipients = access.AllPeriods
            .GroupBy(period => period.UserId)
            .Where(group => ChatMembershipRules.CanRead(group))
            .Select(group => group.Key)
            .ToList();
        return EnqueueOutboxAsync(
            conversationId,
            ChatOutboxEventTypes.ReactionChanged,
            $"chat:reaction:{conversationId}:{messageId:D}:{dateTime.UtcNow.Ticks}",
            recipients,
            cancellationToken,
            messageId: messageId);
    }
}
