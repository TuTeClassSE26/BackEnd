using TuteClass.Application.Services.Health.Models;

namespace TuteClass.Application.Services.Health;

public sealed class HealthService : IHealthService
{
    public Task<PingResponse> PingAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new PingResponse("TuteClass API is running.", DateTime.UtcNow));
    }
}
