using TuteClass.Application.Services.Communication.Models;

namespace TuteClass.Application.Services.Communication;

/// <summary>
/// Communication use cases including class/direct chat.
/// </summary>
public interface ICommunicationService
{
    Task<IReadOnlyList<ChatConversationSummaryDto>> ListClassConversationsAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<ChatMessageListDto> ListMessagesAsync(
        ListChatMessagesInput input,
        CancellationToken cancellationToken = default);

    Task<ChatMessageListDto> ListMessagesAroundAsync(
        ListChatMessagesAroundInput input,
        CancellationToken cancellationToken = default);

    Task<ChatMentionCandidateListDto> ListMentionCandidatesAsync(
        ListChatMentionCandidatesInput input,
        CancellationToken cancellationToken = default);

    Task<ChatMessageDto> SendMessageAsync(
        SendChatMessageInput input,
        CancellationToken cancellationToken = default);

    Task RecallMessageAsync(
        ChatMessageActionInput input,
        CancellationToken cancellationToken = default);

    Task HideMessageForMeAsync(
        ChatMessageActionInput input,
        CancellationToken cancellationToken = default);

    Task SetReactionAsync(
        SetChatReactionInput input,
        CancellationToken cancellationToken = default);

    Task ClearReactionAsync(
        ChatMessageActionInput input,
        CancellationToken cancellationToken = default);

    Task<ChatPinnedMessageListDto> ListPinnedMessagesAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default);

    Task<ChatPinnedMessageDto> PinMessageAsync(
        ChatMessageActionInput input,
        CancellationToken cancellationToken = default);

    Task UnpinMessageAsync(
        ChatPinActionInput input,
        CancellationToken cancellationToken = default);

    Task<ChatAttachmentDto> UploadAttachmentAsync(
        UploadChatAttachmentInput input,
        CancellationToken cancellationToken = default);

    Task<ChatAttachmentDto> GetAttachmentAsync(
        Guid attachmentId,
        CancellationToken cancellationToken = default);

    Task<ChatAttachmentListDto> ListAttachmentsAsync(
        ListChatAttachmentsInput input,
        CancellationToken cancellationToken = default);

    Task<ChatMessageLinkListDto> ListLinksAsync(
        ListChatLinksInput input,
        CancellationToken cancellationToken = default);

    Task<ChatAttachmentContentResult> OpenAttachmentContentAsync(
        Guid attachmentId,
        long? rangeStart,
        long? rangeEnd,
        CancellationToken cancellationToken = default);

    Task CleanupExpiredChatAttachmentsAsync(CancellationToken cancellationToken = default);

    Task<ChatReadStateDto> UpdateReadStateAsync(
        UpdateChatReadStateInput input,
        CancellationToken cancellationToken = default);

    Task OnStudentBecameActiveAsync(
        Guid classId,
        Guid studentUserId,
        Guid classStudentId,
        CancellationToken cancellationToken = default);

    Task OnStudentRemovedAsync(
        Guid classId,
        Guid studentUserId,
        CancellationToken cancellationToken = default);

    Task OnStudentTransferredAsync(
        Guid sourceClassId,
        Guid targetClassId,
        Guid studentUserId,
        Guid targetClassStudentId,
        CancellationToken cancellationToken = default);

    Task OnStudentLeftAsync(
        Guid classId,
        Guid studentUserId,
        CancellationToken cancellationToken = default);

    Task ReconcileChatMembershipAsync(CancellationToken cancellationToken = default);

    Task ProcessChatOutboxAsync(
        Guid chatOutboxId,
        Guid claimId,
        CancellationToken cancellationToken = default);

    Task<ChatUnreadSummaryDto> GetUnreadSummaryAsync(
        CancellationToken cancellationToken = default);

    Task<ChatUserPreferencesDto> GetUserPreferencesAsync(
        CancellationToken cancellationToken = default);

    Task<ChatUserPreferencesDto> UpdateUserPreferencesAsync(
        UpdateChatUserPreferencesInput input,
        CancellationToken cancellationToken = default);
}
