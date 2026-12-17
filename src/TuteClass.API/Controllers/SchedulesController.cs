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
    [HttpGet("sessions/{sessionId:guid}/attendance")]
    public async Task<IActionResult> Attendance(Guid sessionId, CancellationToken ct) =>
        Ok(await service.GetAttendanceAsync(sessionId, ct));

    [HttpPut("sessions/{sessionId:guid}/attendance")]
    public async Task<IActionResult> SaveAttendance(Guid sessionId,
        [FromBody] SaveAttendanceRequest request,
        CancellationToken ct) => Ok(await service.SaveAttendanceAsync(sessionId,
            new SaveAttendanceInput(request.ExpectedVersion, request.RosterToken,
                request.Students?.Select(student => student is null ? null! :
                    new SaveAttendanceStudent(student.StudentId, student.Status)).ToList()!), ct));

    [HttpGet("sessions/{sessionId:guid}/attendance/me")]
    public async Task<IActionResult> MyAttendance(Guid sessionId, CancellationToken ct) =>
        Ok(await service.GetMyAttendanceAsync(sessionId, ct));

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

    [Authorize(Roles = RoleNames.Teacher)]
    [HttpGet("teacher-stats")]
    [ProducesResponseType(typeof(TeacherSessionStatsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<TeacherSessionStatsDto>> GetTeacherSessionStats(
        [FromQuery] DateTime startDate,
        [FromQuery] DateTime endDate,
        CancellationToken cancellationToken)
    {
        var result = await service.GetTeacherSessionStatsAsync(startDate, endDate, cancellationToken);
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

    [HttpGet("patterns/{patternId:guid}")]
    [ProducesResponseType(typeof(PatternDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PatternDetailDto>> GetPattern(
        Guid patternId,
        CancellationToken cancellationToken)
    {
        var result = await service.GetPatternAsync(patternId, cancellationToken);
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

    [Authorize(Roles = RoleNames.Teacher)]
    [HttpPatch("sessions/{sessionId:guid}/status")]
    [ProducesResponseType(typeof(SessionDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SessionDetailDto>> UpdateSessionStatus(
        Guid sessionId,
        [FromBody] UpdateSessionStatusRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.UpdateSessionStatusAsync(
            sessionId,
            request.ToInput(),
            cancellationToken);
        return Ok(result);
    }

    [Authorize(Roles = RoleNames.Teacher)]
    [HttpPut("sessions/{sessionId:guid}/lesson")]
    [ProducesResponseType(typeof(LessonSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LessonSummaryDto>> UpdateSessionLesson(
        Guid sessionId,
        [FromBody] UpdateSessionLessonRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.UpdateSessionLessonAsync(sessionId, request.ToInput(), cancellationToken);
        return Ok(result);
    }

    [HttpGet("sessions/{sessionId:guid}/comments")]
    [ProducesResponseType(typeof(SessionCommentListDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SessionCommentListDto>> GetSessionComments(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var result = await service.GetSessionCommentsAsync(sessionId, cancellationToken);
        return Ok(result);
    }

    [HttpPost("sessions/{sessionId:guid}/comments")]
    [ProducesResponseType(typeof(SessionCommentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SessionCommentDto>> CreateSessionComment(
        Guid sessionId,
        [FromBody] CreateSessionCommentRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.CreateSessionCommentAsync(sessionId, request.ToInput(), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPut("sessions/{sessionId:guid}/comments/{commentId:guid}")]
    [ProducesResponseType(typeof(SessionCommentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SessionCommentDto>> UpdateSessionComment(
        Guid sessionId,
        Guid commentId,
        [FromBody] UpdateSessionCommentRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.UpdateSessionCommentAsync(sessionId, commentId, request.ToInput(), cancellationToken);
        return Ok(result);
    }

    [HttpDelete("sessions/{sessionId:guid}/comments/{commentId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteSessionComment(
        Guid sessionId,
        Guid commentId,
        CancellationToken cancellationToken)
    {
        await service.DeleteSessionCommentAsync(sessionId, commentId, cancellationToken);
        return NoContent();
    }

    [Authorize(Roles = RoleNames.Teacher)]
    [HttpDelete("sessions/{sessionId:guid}")]
    [ProducesResponseType(typeof(DeleteSessionResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DeleteSessionResultDto>> DeleteSession(
        Guid sessionId,
        [FromQuery] DeleteSessionScope scope = DeleteSessionScope.Single,
        CancellationToken cancellationToken = default)
    {
        var result = await service.DeleteSessionAsync(sessionId, scope, cancellationToken);
        return Ok(result);
    }

    /// <summary>Xem trước số buổi bị xóa / giữ lại cho từng phạm vi xóa.</summary>
    [Authorize(Roles = RoleNames.Teacher)]
    [HttpGet("sessions/{sessionId:guid}/delete-preview")]
    [ProducesResponseType(typeof(DeleteSessionPreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DeleteSessionPreviewDto>> PreviewDeleteSession(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var result = await service.PreviewDeleteSessionAsync(sessionId, cancellationToken);
        return Ok(result);
    }

    [Authorize(Roles = RoleNames.Teacher)]
    [HttpPost("sessions/{sessionId:guid}/convert-to-recurring")]
    [ProducesResponseType(typeof(ConvertToRecurringResultDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ConvertToRecurringResultDto>> ConvertToRecurring(
        Guid sessionId,
        [FromBody] ConvertToRecurringRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.ConvertToRecurringAsync(sessionId, request.ToInput(), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [Authorize(Roles = RoleNames.Teacher)]
    [HttpPost("patterns/{patternId:guid}/preview")]
    [ProducesResponseType(typeof(PatternUpdatePreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PatternUpdatePreviewDto>> PreviewPatternUpdate(
        Guid patternId,
        [FromBody] UpdatePatternRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.PreviewPatternUpdateAsync(patternId, request.ToInput(), cancellationToken);
        return Ok(result);
    }

    [Authorize(Roles = RoleNames.Teacher)]
    [HttpPut("patterns/{patternId:guid}")]
    [ProducesResponseType(typeof(UpdatePatternResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UpdatePatternResultDto>> UpdatePattern(
        Guid patternId,
        [FromBody] UpdatePatternRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.UpdatePatternAsync(patternId, request.ToInput(), cancellationToken);
        return Ok(result);
    }
}
