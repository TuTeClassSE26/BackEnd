using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Health;
using TuteClass.Application.Services.Health.Models;

namespace TuteClass.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class HealthController(IHealthService healthService) : ControllerBase
{
    [HttpGet("ping")]
    [ProducesResponseType(typeof(PingResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<PingResponse>> Ping(CancellationToken cancellationToken)
    {
        var response = await healthService.PingAsync(cancellationToken);
        return Ok(response);
    }
}
