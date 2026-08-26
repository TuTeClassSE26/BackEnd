namespace TuteClass.Infrastructure.Messaging;

public sealed class UnroutableRabbitMqMessageException(ushort replyCode, string? replyText)
    : Exception($"RabbitMQ returned an unroutable message (code {replyCode}, reason {Sanitize(replyText)}).")
{
    public ushort ReplyCode { get; } = replyCode;

    private static string Sanitize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "unavailable";
        var safe = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return safe[..Math.Min(safe.Length, 100)];
    }
}
