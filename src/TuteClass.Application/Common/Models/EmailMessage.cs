namespace TuteClass.Application.Common.Models;

public sealed record EmailMessage(
    IReadOnlyList<EmailRecipient> To,
    string Subject,
    string HtmlBody,
    string? TextBody = null);
