using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Schedules;

namespace TuteClass.API.Controllers;

/// <summary>
/// Skeleton HTTP API for Schedules. Add endpoints here — do not create another controller for this module.
/// </summary>
[Authorize]
[ApiController]
[Route("api/schedules")]
public sealed class SchedulesController(IScheduleService service) : ControllerBase
{
    // Injected for upcoming endpoints — extend this controller only.
    private readonly IScheduleService _service = service;
}
