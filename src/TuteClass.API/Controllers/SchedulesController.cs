using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.Schedules;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Domain.Enums;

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

    [HttpGet("sessions/{sessionId:guid}")]
    [ProducesResponseType(typeof(SessionDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SessionDetailDto>> GetSession(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var result = await service.GetSessionAsync(sessionId, cancellationToken);
        return Ok(result);
    }

    [Authorize(Roles = RoleNames.Teacher)]
    [HttpPatch("sessions/{sessionId:guid}")]
    [ProducesResponseType(typeof(SessionDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SessionDetailDto>> UpdateSession(
        Guid sessionId,
        [FromBody] UpdateSessionRequest request,
        CancellationToken cancellationToken)
    {
        var input = new UpdateSessionInput(
            request.StartDateTime,
            request.EndDateTime,
            request.Location,
            request.MeetingLink);
        var result = await service.UpdateSessionAsync(sessionId, input, cancellationToken);
        return Ok(result);
    }
}
