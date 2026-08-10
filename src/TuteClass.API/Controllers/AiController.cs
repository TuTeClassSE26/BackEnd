using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Ai;

namespace TuteClass.API.Controllers;

/// <summary>
/// Skeleton HTTP API for Ai. Add endpoints here — do not create another controller for this module.
/// </summary>
[Authorize]
[ApiController]
[Route("api/ai")]
public sealed class AiController(IAiOrchestrationService service) : ControllerBase
{
    // Injected for upcoming endpoints — extend this controller only.
    private readonly IAiOrchestrationService _service = service;
}
