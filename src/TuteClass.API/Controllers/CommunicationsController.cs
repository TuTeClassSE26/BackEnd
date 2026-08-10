using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Communication;

namespace TuteClass.API.Controllers;

/// <summary>
/// Skeleton HTTP API for Communication. Add endpoints here — do not create another controller for this module.
/// </summary>
[Authorize]
[ApiController]
[Route("api/communications")]
public sealed class CommunicationsController(ICommunicationService service) : ControllerBase
{
    // Injected for upcoming endpoints — extend this controller only.
    private readonly ICommunicationService _service = service;
}
