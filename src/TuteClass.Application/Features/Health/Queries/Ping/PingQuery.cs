using MediatR;

namespace TuteClass.Application.Features.Health.Queries.Ping;

public sealed record PingQuery : IRequest<PingResponse>;

public sealed record PingResponse(string Message, DateTime TimestampUtc);
