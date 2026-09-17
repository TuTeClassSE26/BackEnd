namespace TuteClass.API.Contracts.Communication;

public sealed record SendChatMessageRequest(
    Guid ClientMessageId,
    string? Text,
    IReadOnlyList<Guid>? AttachmentIds = null,
    IReadOnlyList<ChatContentPartRequest>? ContentParts = null,
    Guid? ReplyToMessageId = null);

public sealed record ChatContentPartRequest(
    string Type,
    string? Text = null,
    Guid? UserId = null);

public sealed record SetChatReactionRequest(string EmojiCode);

public sealed record UpdateChatReadStateRequest(
    long LastReadSequence);

public sealed record UpdateChatUserPreferencesRequest(
    bool SoundEnabled,
    bool DoNotDisturb);
