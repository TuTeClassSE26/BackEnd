using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Ai;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class AiCreditRepository(ApplicationDbContext db) : IAiCreditRepository
{
    public Task<TeacherSubscription?> GetActivePeriodAsync(Guid teacherId, DateTime now, CancellationToken ct)
        => db.Set<TeacherSubscription>()
            .Where(x => x.TeacherId == teacherId && x.AllowsAi && x.StartsAt <= now && x.EndsAt > now)
            .OrderBy(x => x.StartsAt)
            .FirstOrDefaultAsync(ct);

    public Task<TeacherSubscription?> GetPeriodAsync(Guid teacherSubscriptionId, CancellationToken ct)
        => db.Set<TeacherSubscription>().FirstOrDefaultAsync(x => x.TeacherSubscriptionId == teacherSubscriptionId, ct);

    public Task<Guid?> GetTeacherIdByUserIdAsync(Guid userId, CancellationToken ct)
        => db.TeacherProfiles.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => (Guid?)x.TeacherId)
            .FirstOrDefaultAsync(ct);

    public Task<Guid?> GetTeacherUserIdAsync(Guid teacherId, CancellationToken ct)
        => db.TeacherProfiles.AsNoTracking()
            .Where(x => x.TeacherId == teacherId)
            .Select(x => (Guid?)x.UserId)
            .FirstOrDefaultAsync(ct);

    public void AddReservation(AiCreditReservation reservation) => db.Add(reservation);

    public Task<AiCreditReservation?> GetReservationAsync(Guid reservationId, CancellationToken ct)
        => db.Set<AiCreditReservation>().FirstOrDefaultAsync(x => x.ReservationId == reservationId, ct);

    public async Task<(Guid ReservationId, Guid TeacherId)?> FindReservationKeyAsync(Guid reservationId, CancellationToken ct)
    {
        var row = await db.Set<AiCreditReservation>().AsNoTracking()
            .Where(x => x.ReservationId == reservationId)
            .Select(x => new { x.ReservationId, x.TeacherId })
            .FirstOrDefaultAsync(ct);
        return row is null ? null : (row.ReservationId, row.TeacherId);
    }

    public async Task<(Guid ReservationId, Guid TeacherId)?> FindReservationKeyByReferenceAsync(Guid referenceId, CancellationToken ct)
    {
        var row = await db.Set<AiCreditReservation>().AsNoTracking()
            .Where(x => x.ReferenceId == referenceId)
            .Select(x => new { x.ReservationId, x.TeacherId })
            .FirstOrDefaultAsync(ct);
        return row is null ? null : (row.ReservationId, row.TeacherId);
    }

    public async Task<IReadOnlyList<Guid>> ListExpiredReservationIdsAsync(DateTime now, int take, CancellationToken ct)
        => await db.Set<AiCreditReservation>().AsNoTracking()
            .Where(x => x.Status == AiCreditReservationStatus.Reserved && x.ExpiresAt <= now)
            .OrderBy(x => x.ExpiresAt)
            .Select(x => x.ReservationId)
            .Take(take)
            .ToListAsync(ct);

    public void AddUsageLog(AIRequest request) => db.Add(request);

    public Task<AIRequest?> FindLatestUsageLogAsync(Guid userId, string feature, DateTime since, CancellationToken ct)
        => db.Set<AIRequest>()
            .Where(x => x.UserId == userId && x.FeatureType == feature && x.CreatedAt >= since)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);
}
