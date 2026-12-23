using TuteClass.Application.Services.Communication.Models;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Application.IRepository;

/// <summary>
/// Persistence port for Communication, including chat tables.
/// </summary>
public interface ICommunicationRepository
{
    Task<ChatClassContext?> GetClassContextAsync(Guid classId, CancellationToken cancellationToken = default);

    Task<ChatEnrollmentContext?> GetEnrollmentContextAsync(
        Guid classId,
        Guid studentProfileId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatActiveStudentContext>> GetActiveStudentsAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<ChatConversation?> GetClassConversationAsync(Guid classId, CancellationToken cancellationToken = default);

    Task<ChatConversation?> GetDirectConversationAsync(
        Guid classId,
        Guid teacherUserId,
        Guid studentUserId,
        CancellationToken cancellationToken = default);

    Task<ChatConversation?> GetConversationByIdAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default);

    Task<ChatConversation?> GetConversationForUpdateAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatConversation>> GetConversationsForClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatConversation>> ListClassKindConversationsAsync(
        int limit,
        CancellationToken cancellationToken = default);

    Task AddConversationAsync(ChatConversation conversation, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatMembershipPeriod>> GetPeriodsAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatMembershipPeriod>> GetPeriodsForUserAsync(
        Guid conversationId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task AddPeriodAsync(ChatMembershipPeriod period, CancellationToken cancellationToken = default);

    Task<ChatMessage?> GetMessageByClientIdAsync(
        Guid conversationId,
        Guid senderUserId,
        Guid clientMessageId,
        CancellationToken cancellationToken = default);

    Task AddMessageAsync(ChatMessage message, CancellationToken cancellationToken = default);

    Task<ChatMessage?> GetMessageByIdAsync(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken = default);

    Task<ChatMessage?> GetMessageForUpdateAsync(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatMessage>> ListMessagesAroundAsync(
        Guid conversationId,
        long sequence,
        int beforeCount,
        int afterCount,
        CancellationToken cancellationToken = default);

    Task<IReadOnlySet<Guid>> ListHiddenMessageIdsAsync(
        Guid conversationId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<ChatMessageUserState?> GetUserStateAsync(
        Guid messageId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task AddUserStateAsync(ChatMessageUserState state, CancellationToken cancellationToken = default);

    Task<ChatReaction?> GetReactionAsync(
        Guid messageId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task AddReactionAsync(ChatReaction reaction, CancellationToken cancellationToken = default);

    Task RemoveReactionAsync(ChatReaction reaction, CancellationToken cancellationToken = default);

    Task AddMentionAsync(ChatMessageMention mention, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatMessage>> ListMessagesAsync(
        Guid conversationId,
        long? beforeSequence,
        long? afterSequence,
        int limit,
        CancellationToken cancellationToken = default);

    Task<ChatMessage?> GetLastUserMessageAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default);

    Task<ChatMessage?> GetLastVisibleUserMessageAsync(
        Guid conversationId,
        Guid readerUserId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<long>> ListUnreadSequencesAsync(
        Guid conversationId,
        Guid readerUserId,
        long lastReadSequence,
        CancellationToken cancellationToken = default);

    Task<ChatReadState?> GetReadStateAsync(
        Guid conversationId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task AddReadStateAsync(ChatReadState state, CancellationToken cancellationToken = default);

    Task AddOutboxAsync(ChatOutbox item, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatOutbox>> ClaimDueOutboxAsync(
        Guid claimId,
        DateTime utcNow,
        DateTime leaseExpiresAt,
        int batchSize,
        CancellationToken cancellationToken = default);

    Task<ChatOutbox?> GetOwnedOutboxAsync(
        Guid chatOutboxId,
        Guid claimId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, (string FullName, string RoleName)>> GetUserDirectoryAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default);

    Task AddAttachmentAsync(ChatAttachment attachment, CancellationToken cancellationToken = default);

    Task<ChatAttachment?> GetAttachmentByIdAsync(
        Guid attachmentId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatAttachment>> GetAttachmentsByIdsForUpdateAsync(
        IReadOnlyCollection<Guid> attachmentIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatAttachment>> ListUnattachedByUploaderAsync(
        Guid conversationId,
        Guid uploadedByUserId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatAttachment>> ListAttachedAsync(
        Guid conversationId,
        IReadOnlyCollection<string> mediaKinds,
        long? beforeSequence,
        int limit,
        Guid readerUserId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatAttachment>> ListExpiredUnattachedAsync(
        DateTime utcNow,
        int limit,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatMessagePin>> ListActivePinsAsync(
        Guid conversationId,
        CancellationToken cancellationToken = default);

    Task<ChatMessagePin?> GetActivePinByMessageAsync(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken = default);

    Task<ChatMessagePin?> GetPinByIdAsync(
        Guid conversationId,
        Guid pinId,
        CancellationToken cancellationToken = default);

    Task AddPinAsync(ChatMessagePin pin, CancellationToken cancellationToken = default);

    Task AddMessageLinkAsync(ChatMessageLink link, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatMessageLink>> ListMessageLinksAsync(
        Guid conversationId,
        long? beforeSequence,
        int limit,
        Guid readerUserId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatMessage>> ListMessagesMissingLinksAsync(
        Guid conversationId,
        int limit,
        CancellationToken cancellationToken = default);

    Task<ChatUserPreferences?> GetUserPreferencesAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task AddUserPreferencesAsync(
        ChatUserPreferences preferences,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatUnreadClassDto>> GetUnreadSummaryAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}
