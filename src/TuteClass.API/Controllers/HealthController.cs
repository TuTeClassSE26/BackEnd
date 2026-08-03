using MediatR;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Features.Health.Queries.Ping;

namespace TuteClass.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class HealthController(ISender sender) : ControllerBase
{
    [HttpGet("ping")]
    [ProducesResponseType(typeof(PingResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<PingResponse>> Ping(CancellationToken cancellationToken)
    {
        var response = await sender.Send(new PingQuery(), cancellationToken);
        return Ok(response);
    }
}
