using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Tuition;

namespace TuteClass.API.Controllers;

/// <summary>
/// Skeleton HTTP API for Tuition. Add endpoints here — do not create another controller for this module.
/// </summary>
[Authorize]
[ApiController]
[Route("api/tuition")]
public sealed class TuitionController(ITuitionService service) : ControllerBase
{
    // Injected for upcoming endpoints — extend this controller only.
    private readonly ITuitionService _service = service;
}
