namespace TuteClass.Application.Common.Models;

public sealed record EmailRecipient(
    string Email,
    string? Name = null);
