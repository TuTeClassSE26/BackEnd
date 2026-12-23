using System.ComponentModel.DataAnnotations;

namespace TuteClass.Infrastructure.BackgroundServices;

public sealed class InvitationExpirationOptions
{
    public const string SectionName = "InvitationExpiration";

    [Range(1, int.MaxValue, ErrorMessage = "IntervalMinutes must be greater than 0.")]
    public int IntervalMinutes { get; set; } = 15;
}
