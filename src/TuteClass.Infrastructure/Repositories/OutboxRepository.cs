using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class OutboxRepository(ApplicationDbContext context) : IOutboxRepository
{
    public Task<OutboxMessage?> GetByAggregateAsync(string eventType, string aggregateId, CancellationToken cancellationToken = default)
        => context.OutboxMessages.AsNoTracking().Where(m => m.EventType == eventType && m.AggregateId == aggregateId)
            .OrderByDescending(m => m.CreatedAt).FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(OutboxMessage message, CancellationToken cancellationToken = default)
    {
        await context.OutboxMessages.AddAsync(message, cancellationToken);
    }

    public async Task<IReadOnlyList<OutboxMessage>> ClaimPendingMessagesAsync(
        Guid claimId,
        DateTime claimedAtUtc,
        DateTime claimExpiresAtUtc,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        if (claimId == Guid.Empty) throw new ArgumentException("Claim ID must not be empty.", nameof(claimId));
        if (claimExpiresAtUtc <= claimedAtUtc)
        {
            throw new ArgumentException("Claim expiry must be later than the claim time.", nameof(claimExpiresAtUtc));
        }

        var eligibleQuery = context.OutboxMessages.Where(m =>
            (m.Status == OutboxMessageStatus.Pending &&
             (m.NextRetryAt == null || m.NextRetryAt <= claimedAtUtc)) ||
            (m.Status == OutboxMessageStatus.Publishing &&
             (m.ClaimExpiresAt == null || m.ClaimExpiresAt <= claimedAtUtc)));

        var candidateIds = await eligibleQuery
            .AsNoTracking()
            .OrderBy(m => m.CreatedAt)
            .ThenBy(m => m.Id)
            .Select(m => m.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        if (candidateIds.Count == 0) return [];

        if (context.Database.IsRelational())
        {
            var newConcurrencyToken = Guid.NewGuid();
            await context.OutboxMessages
                .Where(m => candidateIds.Contains(m.Id) &&
                    ((m.Status == OutboxMessageStatus.Pending &&
                      (m.NextRetryAt == null || m.NextRetryAt <= claimedAtUtc)) ||
                     (m.Status == OutboxMessageStatus.Publishing &&
                      (m.ClaimExpiresAt == null || m.ClaimExpiresAt <= claimedAtUtc))))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(m => m.Status, OutboxMessageStatus.Publishing)
                    .SetProperty(m => m.ClaimId, claimId)
                    .SetProperty(m => m.ClaimExpiresAt, claimExpiresAtUtc)
                    .SetProperty(m => m.ConcurrencyToken, newConcurrencyToken), cancellationToken);
        }
        else
        {
            var candidates = await context.OutboxMessages
                .Where(m => candidateIds.Contains(m.Id) &&
                    ((m.Status == OutboxMessageStatus.Pending &&
                      (m.NextRetryAt == null || m.NextRetryAt <= claimedAtUtc)) ||
                     (m.Status == OutboxMessageStatus.Publishing &&
                      (m.ClaimExpiresAt == null || m.ClaimExpiresAt <= claimedAtUtc))))
                .ToListAsync(cancellationToken);

            foreach (var candidate in candidates)
            {
                candidate.Status = OutboxMessageStatus.Publishing;
                candidate.ClaimId = claimId;
                candidate.ClaimExpiresAt = claimExpiresAtUtc;
            }

            await context.SaveChangesAsync(cancellationToken);
        }

        return await context.OutboxMessages
            .Where(m => m.Status == OutboxMessageStatus.Publishing && m.ClaimId == claimId)
            .OrderBy(m => m.CreatedAt)
            .ThenBy(m => m.Id)
            .ToListAsync(cancellationToken);
    }

    public void Update(OutboxMessage message)
    {
        context.OutboxMessages.Update(message);
    }
}
