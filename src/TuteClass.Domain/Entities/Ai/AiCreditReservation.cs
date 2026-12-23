using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Ai;

/// <summary>
/// AI credits held for one AI call or job before it runs, so concurrent features cannot
/// overspend a teacher's subscription period. Settled with the real usage afterwards.
/// </summary>
public sealed class AiCreditReservation
{
    public Guid ReservationId { get; set; } = Guid.NewGuid();

    public Guid TeacherId { get; set; }

    /// <summary>Teacher subscription period whose credit balance is charged.</summary>
    public Guid TeacherSubscriptionId { get; set; }

    /// <summary>User who triggered the feature (the teacher, or a student of their class).</summary>
    public Guid RequestedByUserId { get; set; }

    public string Feature { get; set; } = string.Empty;

    /// <summary>Outbox message id of an AI job; the AI service echoes it on the job's events.</summary>
    public Guid? ReferenceId { get; set; }

    public int EstimatedCredits { get; set; }

    public int? ChargedCredits { get; set; }

    public int InputTokens { get; set; }

    public int OutputTokens { get; set; }

    public decimal? CostUsd { get; set; }

    public AiCreditReservationStatus Status { get; set; } = AiCreditReservationStatus.Reserved;

    public DateTime CreatedAt { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? CompletedAt { get; set; }
}
