namespace TuteClass.Domain.Enums;

public static class ChatReactionCodes
{
    public const string ThumbsUp = "👍";
    public const string Heart = "❤️";
    public const string Laugh = "😂";
    public const string Surprise = "😮";
    public const string Cry = "😢";
    public const string Angry = "😡";

    public static readonly IReadOnlyList<string> Allowlist =
    [
        ThumbsUp,
        Heart,
        Laugh,
        Surprise,
        Cry,
        Angry
    ];

    public static bool IsAllowed(string? emojiCode)
        => !string.IsNullOrWhiteSpace(emojiCode) && Allowlist.Contains(emojiCode);
}
