using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.API.Controllers;

/// <summary>
/// HTTP API for Schedules. Add endpoints here — do not create another controller for this module.
/// </summary>
[Authorize]
[ApiController]
[Route("api/schedules")]
public sealed class SchedulesController(IScheduleService service) : ControllerBase
{
    [HttpGet("calendar-config")]
    [ProducesResponseType(typeof(CalendarConfigDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CalendarConfigDto>> GetCalendarConfig(
        [FromQuery] Guid classId,
        CancellationToken cancellationToken)
    {
        var result = await service.GetCalendarConfigAsync(classId, cancellationToken);
        return Ok(result);
    }
}
