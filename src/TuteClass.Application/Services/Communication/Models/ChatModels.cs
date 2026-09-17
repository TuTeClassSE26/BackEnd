namespace TuteClass.Application.Services.Communication.Models;

public sealed record ChatClassContext(
    Guid ClassId,
    string ClassName,
    string SubjectName,
    string Status,
    Guid TeacherId,
    Guid TeacherUserId,
    string TeacherDisplayName,
    string? TeacherAvatarUrl = null);

public sealed record ChatEnrollmentContext(
    Guid ClassStudentId,
    Guid StudentId,
    Guid StudentUserId,
    string Status);

public sealed record ChatActiveStudentContext(
    Guid StudentId,
    Guid UserId,
    Guid ClassStudentId,
    string DisplayName,
    string? AvatarUrl = null);

public sealed record ChatConversationSummaryDto(
    Guid ConversationId,
    Guid ClassId,
    string Kind,
    string Status,
    string AccessState,
    bool CanSend,
    bool CanRead,
    int UnreadCount,
    long LastSequence,
    string? LastMessagePreview,
    DateTime? LastMessageAt,
    Guid? PeerUserId,
    string? PeerDisplayName,
    string? PeerAvatarUrl,
    Guid? PeerStudentId,
    int? MemberCount);

public sealed record ChatUnreadClassDto(
    Guid ClassId,
    string ClassName,
    int UnreadCount);

public sealed record ChatUnreadSummaryDto(
    int TotalUnread,
    IReadOnlyList<ChatUnreadClassDto> Classes);

public sealed record ChatUserPreferencesDto(
    bool SoundEnabled,
    bool DoNotDisturb);

public sealed record UpdateChatUserPreferencesInput(
    bool SoundEnabled,
    bool DoNotDisturb);

public sealed record ChatContentPartDto(
    string Type,
    string? Text = null,
    Guid? UserId = null);

public sealed record ChatReactionSummaryDto(
    string EmojiCode,
    int Count,
    bool Mine);

public sealed record ChatMessageCapabilitiesDto(
    bool CanReply,
    bool CanReact,
    bool CanRecall,
    bool CanDeleteForMe,
    bool CanPin,
    bool CanUnpin);

public sealed record ChatReplyPreviewDto(
    string Status,
    Guid? MessageId = null,
    string? SenderDisplayName = null,
    string? Snippet = null,
    string? MediaLabel = null);

public sealed record ChatMentionCandidateDto(
    Guid UserId,
    string DisplayName,
    string Role);

public sealed record ChatMentionCandidateListDto(
    IReadOnlyList<ChatMentionCandidateDto> Items);

public sealed record ChatMessageDto(
    Guid MessageId,
    Guid ConversationId,
    long Sequence,
    Guid SenderUserId,
    string SenderDisplayName,
    string SenderRole,
    Guid ClientMessageId,
    string? Text,
    string Kind,
    DateTime SentAt,
    IReadOnlyList<ChatAttachmentDto> Attachments,
    IReadOnlyList<ChatContentPartDto> ContentParts,
    bool IsRetracted,
    ChatReplyPreviewDto? ReplyPreview,
    IReadOnlyList<ChatReactionSummaryDto> Reactions,
    ChatMessageCapabilitiesDto Capabilities,
    bool IsPinned);

public sealed record ChatAttachmentDto(
    Guid AttachmentId,
    Guid ConversationId,
    Guid? MessageId,
    string OriginalFileName,
    string MediaKind,
    string ContentType,
    long SizeBytes,
    int? Width,
    int? Height,
    string Status,
    int? DurationMs = null);

public sealed record ChatAttachmentListItemDto(
    Guid AttachmentId,
    Guid ConversationId,
    Guid MessageId,
    string OriginalFileName,
    string MediaKind,
    string ContentType,
    long SizeBytes,
    int? Width,
    int? Height,
    string Status,
    DateTime SentAt,
    long Sequence,
    string SenderDisplayName,
    int? DurationMs = null);

public sealed record ChatAttachmentListDto(
    IReadOnlyList<ChatAttachmentListItemDto> Items,
    bool HasMore,
    long? NextBeforeSequence);

public sealed record ChatAttachmentContentResult(
    Stream Stream,
    string ContentType,
    string FileName,
    string MediaKind,
    long TotalLength,
    long RangeStart,
    long RangeEnd,
    bool IsPartial);

public sealed record ChatMessageListDto(
    IReadOnlyList<ChatMessageDto> Items,
    bool HasMore,
    long? NextBeforeSequence);

public sealed record ChatReadStateDto(
    Guid ConversationId,
    long LastReadSequence);

public sealed record ListChatMessagesInput(
    Guid ConversationId,
    long? BeforeSequence,
    long? AfterSequence,
    int? Limit);

public sealed record ListChatAttachmentsInput(
    Guid ConversationId,
    string MediaKind,
    long? BeforeSequence,
    int? Limit);

public sealed record ListChatLinksInput(
    Guid ConversationId,
    long? BeforeSequence,
    int? Limit);

public sealed record ChatMessageLinkDto(
    Guid MessageLinkId,
    Guid MessageId,
    string Url,
    string Title,
    string Host,
    DateTime SentAt,
    long Sequence,
    string SenderDisplayName);

public sealed record ChatMessageLinkListDto(
    IReadOnlyList<ChatMessageLinkDto> Items,
    bool HasMore,
    long? NextBeforeSequence);

public sealed record SendChatMessageInput(
    Guid ConversationId,
    Guid ClientMessageId,
    string Text,
    IReadOnlyList<Guid>? AttachmentIds = null,
    IReadOnlyList<ChatContentPartDto>? ContentParts = null,
    Guid? ReplyToMessageId = null);

public sealed record ListChatMessagesAroundInput(
    Guid ConversationId,
    Guid MessageId,
    int? Limit);

public sealed record ListChatMentionCandidatesInput(
    Guid ConversationId,
    string? Query,
    int? Limit);

public sealed record ChatMessageActionInput(
    Guid ConversationId,
    Guid MessageId);

public sealed record SetChatReactionInput(
    Guid ConversationId,
    Guid MessageId,
    string EmojiCode);

public sealed record ChatPinActionInput(
    Guid ConversationId,
    Guid PinId);

public sealed record ChatPinnedMessageDto(
    Guid PinId,
    Guid? MessageId,
    string? SenderDisplayName,
    string? Preview,
    string? MediaLabel,
    DateTime PinnedAt,
    bool CanUnpin,
    bool IsHiddenPlaceholder);

public sealed record ChatPinnedMessageListDto(
    IReadOnlyList<ChatPinnedMessageDto> Items,
    int PinLimit,
    bool CanManagePins);

public sealed record UploadChatAttachmentInput(
    Guid ConversationId,
    string FileName,
    string ContentType,
    Stream Content,
    long SizeBytes);

public sealed record UpdateChatReadStateInput(
    Guid ConversationId,
    long LastReadSequence);
