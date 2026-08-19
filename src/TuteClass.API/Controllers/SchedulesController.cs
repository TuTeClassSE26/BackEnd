using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.Schedules;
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

    [HttpGet("calendar")]
    [ProducesResponseType(typeof(ScheduleCalendarResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ScheduleCalendarResponseDto>> GetCalendar(
        [FromQuery] DateTime startDate,
        [FromQuery] DateTime endDate,
        [FromQuery] Guid? classId,
        CancellationToken cancellationToken)
    {
        var result = await service.GetCalendarAsync(startDate, endDate, classId, cancellationToken);
        return Ok(result);
    }

    [HttpGet("my-classes")]
    [ProducesResponseType(typeof(IReadOnlyList<ClassItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<ClassItemDto>>> GetMyClasses(
        CancellationToken cancellationToken)
    {
        var result = await service.GetMyClassesAsync(cancellationToken);
        return Ok(result);
    }

    [HttpPost("create")]
    [ProducesResponseType(typeof(CreateScheduleResultDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<CreateScheduleResultDto>> CreateSchedule(
        [FromBody] CreateScheduleRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.CreateScheduleAsync(request.ToInput(), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }
}

