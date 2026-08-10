using TuteClass.Application.Services.Health.Models;

namespace TuteClass.Application.Services.Health;

public interface IHealthService
{
    Task<PingResponse> PingAsync(CancellationToken cancellationToken = default);
}
