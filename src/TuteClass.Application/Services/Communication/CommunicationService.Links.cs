using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Communication.Helpers;
using TuteClass.Application.Services.Communication.Models;
using TuteClass.Application.Services.Communication.Validators;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Application.Services.Communication;

public sealed partial class CommunicationService
{
    public async Task<ChatMessageLinkListDto> ListLinksAsync(
        ListChatLinksInput input,
        CancellationToken cancellationToken = default)
    {
        await listLinksValidator.ValidateAndThrowAppAsync(input, cancellationToken);
        var userId = await GetRequiredUserIdAsync();
        var access = await RequireReadableConversationAsync(input.ConversationId, userId, cancellationToken);
        var limit = input.Limit ?? ListChatLinksInputValidator.DefaultLimit;

        await BackfillMissingLinksAsync(input.ConversationId, cancellationToken);

        var raw = await communicationRepository.ListMessageLinksAsync(
            input.ConversationId,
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

        var items = visible.Select(item => MapLink(item, directory)).ToList();
        var hasMore = raw.Count == limit;
        long? nextBefore = hasMore && items.Count > 0
            ? items[^1].Sequence
            : null;

        logger.LogInformation(
            "Chat links listed; UserId={UserId}, ConversationId={ConversationId}, Count={Count}",
            userId,
            input.ConversationId,
            items.Count);

        return new ChatMessageLinkListDto(items, hasMore, nextBefore);
    }

    private async Task PersistMessageLinksAsync(ChatMessage message, CancellationToken cancellationToken)
    {
        foreach (var extracted in ChatHttpLinkExtractor.Extract(message.Text))
        {
            await communicationRepository.AddMessageLinkAsync(
                new ChatMessageLink
                {
                    ConversationId = message.ConversationId,
                    MessageId = message.MessageId,
                    Url = extracted.Url,
                    Host = extracted.Host,
                    Title = extracted.Title
                },
                cancellationToken);
        }
    }

    private async Task BackfillMissingLinksAsync(Guid conversationId, CancellationToken cancellationToken)
    {
        var pending = await communicationRepository.ListMessagesMissingLinksAsync(
            conversationId,
            ListChatLinksInputValidator.BackfillBatch,
            cancellationToken);
        if (pending.Count == 0)
        {
            return;
        }

        var added = 0;
        foreach (var message in pending)
        {
            var links = ChatHttpLinkExtractor.Extract(message.Text);
            foreach (var extracted in links)
            {
                await communicationRepository.AddMessageLinkAsync(
                    new ChatMessageLink
                    {
                        ConversationId = message.ConversationId,
                        MessageId = message.MessageId,
                        Url = extracted.Url,
                        Host = extracted.Host,
                        Title = extracted.Title
                    },
                    cancellationToken);
                added++;
            }
        }

        if (added > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation(
            "Chat links backfilled; ConversationId={ConversationId}, Messages={Messages}, Links={Links}",
            conversationId,
            pending.Count,
            added);
    }

    private static ChatMessageLinkDto MapLink(
        ChatMessageLink link,
        IReadOnlyDictionary<Guid, (string FullName, string RoleName)> directory)
    {
        var message = link.Message!;
        directory.TryGetValue(message.SenderUserId, out var sender);
        return new ChatMessageLinkDto(
            link.MessageLinkId,
            message.MessageId,
            link.Url,
            link.Title,
            link.Host,
            message.SentAt,
            message.Sequence,
            sender.FullName ?? string.Empty);
    }
}
