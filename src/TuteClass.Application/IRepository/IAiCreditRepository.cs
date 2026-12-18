using TuteClass.Domain.Entities.Ai;
using TuteClass.Domain.Entities.Subscriptions;

namespace TuteClass.Application.IRepository;

public interface IAiCreditRepository
{
    /// <summary>Tracked AI-enabled period covering <paramref name="now"/>, if any.</summary>
    Task<TeacherSubscription?> GetActivePeriodAsync(Guid teacherId, DateTime now, CancellationToken ct);

    /// <summary>Tracked period by id.</summary>
    Task<TeacherSubscription?> GetPeriodAsync(Guid teacherSubscriptionId, CancellationToken ct);

    Task<Guid?> GetTeacherIdByUserIdAsync(Guid userId, CancellationToken ct);

    Task<Guid?> GetTeacherUserIdAsync(Guid teacherId, CancellationToken ct);

    void AddReservation(AiCreditReservation reservation);

    /// <summary>Tracked reservation; load only after taking the teacher lock.</summary>
    Task<AiCreditReservation?> GetReservationAsync(Guid reservationId, CancellationToken ct);

    /// <summary>Untracked (ReservationId, TeacherId) lookup used to pick the lock before loading.</summary>
    Task<(Guid ReservationId, Guid TeacherId)?> FindReservationKeyAsync(Guid reservationId, CancellationToken ct);

    /// <summary>Untracked (ReservationId, TeacherId) of the reservation created for an AI job message.</summary>
    Task<(Guid ReservationId, Guid TeacherId)?> FindReservationKeyByReferenceAsync(Guid referenceId, CancellationToken ct);

    Task<IReadOnlyList<Guid>> ListExpiredReservationIdsAsync(DateTime now, int take, CancellationToken ct);

    void AddUsageLog(AIRequest request);

    /// <summary>Tracked newest usage log of a feature for a user, written at or after <paramref name="since"/>.</summary>
    Task<AIRequest?> FindLatestUsageLogAsync(Guid userId, string feature, DateTime since, CancellationToken ct);
}
