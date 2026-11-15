using Microsoft.Extensions.Logging;

namespace TuteClass.Application.Services.AiCredits;

/// <summary>
/// Credits held for an AI job that is being queued. Call <see cref="Keep"/> once the job's outbox
/// message is committed; disposing without it (validation error, storage failure) returns the hold.
/// </summary>
public sealed class AiCreditHold : IAsyncDisposable
{
    private readonly IAiCreditService? _service;
    private readonly ILogger? _logger;
    private bool _kept;

    private AiCreditHold(IAiCreditService? service, Guid? reservationId, ILogger? logger)
    {
        _service = service;
        ReservationId = reservationId;
        _logger = logger;
    }

    /// <summary>A hold that does nothing (credits disabled for this service instance).</summary>
    public static AiCreditHold None { get; } = new(null, null, null);

    public Guid? ReservationId { get; }

    public static async Task<AiCreditHold> ReserveAsync(
        IAiCreditService service,
        Guid teacherId,
        string feature,
        int units,
        Guid outboxMessageId,
        ILogger logger,
        CancellationToken ct)
    {
        var id = await service.ReserveAsync(teacherId, feature, units, outboxMessageId, ct);
        return new AiCreditHold(service, id, logger);
    }

    /// <summary>The job is queued; it now settles from its terminal AI event.</summary>
    public void Keep() => _kept = true;

    public async ValueTask DisposeAsync()
    {
        if (_kept || _service is null || ReservationId is null) return;
        try
        {
            await _service.ReleaseAsync(ReservationId.Value, AiUsage.None, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to return AI credit hold {ReservationId}; the expiry job will return it.",
                ReservationId);
        }
    }
}

/// <summary>Several job holds that are kept or returned together.</summary>
public sealed class AiCreditHoldGroup : IAsyncDisposable
{
    private readonly List<AiCreditHold> _holds = [];

    public void Add(AiCreditHold hold) => _holds.Add(hold);

    public void KeepAll()
    {
        foreach (var hold in _holds) hold.Keep();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var hold in _holds) await hold.DisposeAsync();
    }
}
