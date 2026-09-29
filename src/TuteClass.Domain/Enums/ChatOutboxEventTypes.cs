namespace TuteClass.Domain.Enums;

public static class ChatOutboxEventTypes
{
    public const string MessageCreated = "MessageCreated";
    public const string ReadStateUpdated = "ReadStateUpdated";
    public const string AccessChanged = "AccessChanged";
    public const string MessageRecalled = "MessageRecalled";
    public const string ReactionChanged = "ReactionChanged";
    public const string MessageHiddenForMe = "MessageHiddenForMe";
    public const string MessagePinned = "MessagePinned";
    public const string MessageUnpinned = "MessageUnpinned";
}
