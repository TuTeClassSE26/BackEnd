using MediatR;

namespace TuteClass.Application.Features.Health.Queries.Ping;

public sealed class PingQueryHandler : IRequestHandler<PingQuery, PingResponse>
{
    public Task<PingResponse> Handle(PingQuery request, CancellationToken cancellationToken)
    {
        var response = new PingResponse("TuteClass API is running.", DateTime.UtcNow);
        return Task.FromResult(response);
    }
}
