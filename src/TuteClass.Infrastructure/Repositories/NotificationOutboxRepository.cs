using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Notifications;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class NotificationOutboxRepository(ApplicationDbContext context) : INotificationOutboxRepository
{
    public async Task AddAsync(NotificationOutbox entity, CancellationToken cancellationToken = default)
    {
        await context.NotificationOutbox.AddAsync(entity, cancellationToken);
    }

    public Task<bool> OperationKeyExistsAsync(string operationKey, CancellationToken cancellationToken = default)
    {
        return context.NotificationOutbox
            .AsNoTracking()
            .AnyAsync(e => e.OperationKey == operationKey, cancellationToken);
    }

    public async Task<IReadOnlyList<NotificationOutbox>> ClaimDueAsync(
        Guid claimId,
        DateTime utcNow,
        DateTime leaseExpiresAt,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        if (context.Database.IsNpgsql())
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            var ids = await context.Database
                .SqlQuery<Guid>($"""
                    WITH cte AS (
                        SELECT "NotificationOutboxId"
                        FROM "NotificationOutbox"
                        WHERE ("Status" = {NotificationOutboxStatus.Pending}
                               AND ("NextAttemptAt" IS NULL OR "NextAttemptAt" <= {utcNow}))
                           OR ("Status" = {NotificationOutboxStatus.Processing}
                               AND "LeaseExpiresAt" IS NOT NULL
                               AND "LeaseExpiresAt" <= {utcNow})
                        ORDER BY "OccurredAt", "NotificationOutboxId"
                        FOR UPDATE SKIP LOCKED
                        LIMIT {batchSize}
                    )
                    UPDATE "NotificationOutbox" AS o
                    SET "Status" = {NotificationOutboxStatus.Processing},
                        "ClaimId" = {claimId},
                        "LeaseExpiresAt" = {leaseExpiresAt},
                        "UpdatedAt" = {utcNow}
                    FROM cte
                    WHERE o."NotificationOutboxId" = cte."NotificationOutboxId"
                    RETURNING o."NotificationOutboxId" AS "Value"
                    """)
                .ToListAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            if (ids.Count == 0)
            {
                return [];
            }

            return await context.NotificationOutbox
                .Where(e => ids.Contains(e.NotificationOutboxId) && e.ClaimId == claimId)
                .ToListAsync(cancellationToken);
        }

        var candidates = await context.NotificationOutbox
            .Where(e =>
                (e.Status == NotificationOutboxStatus.Pending
                 && (e.NextAttemptAt == null || e.NextAttemptAt <= utcNow))
                || (e.Status == NotificationOutboxStatus.Processing
                    && e.LeaseExpiresAt != null
                    && e.LeaseExpiresAt <= utcNow))
            .OrderBy(e => e.OccurredAt)
            .ThenBy(e => e.NotificationOutboxId)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        foreach (var candidate in candidates)
        {
            candidate.Status = NotificationOutboxStatus.Processing;
            candidate.ClaimId = claimId;
            candidate.LeaseExpiresAt = leaseExpiresAt;
            candidate.UpdatedAt = utcNow;
        }

        if (candidates.Count > 0)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return candidates;
    }

    public Task<NotificationOutbox?> GetOwnedAsync(
        Guid notificationOutboxId,
        Guid claimId,
        CancellationToken cancellationToken = default)
    {
        return context.NotificationOutbox.FirstOrDefaultAsync(
            e => e.NotificationOutboxId == notificationOutboxId
                 && e.ClaimId == claimId
                 && e.Status == NotificationOutboxStatus.Processing,
            cancellationToken);
    }
}
