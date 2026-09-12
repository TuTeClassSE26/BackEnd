using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.Assignments;
using TuteClass.Application.Services.Assignments;
using TuteClass.Domain.Enums;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.API.Controllers;

[Authorize(Roles = RoleNames.Teacher)]
[ApiController]
[Route("api/assignments")]
public sealed class AssignmentsController(IAssignmentService service) : ControllerBase
{
    [HttpGet("{assignmentId:guid}/anti-cheat-report")]
    public async Task<ActionResult<AntiCheatPage<TeacherAntiCheatAttemptDto>>> GetAntiCheatReport(
        Guid assignmentId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken cancellationToken = default)
        => Ok(await service.GetAntiCheatReportAsync(assignmentId, page, pageSize, cancellationToken));

    [HttpGet("{assignmentId:guid}/attempts/{attemptId:guid}/violations")]
    public async Task<ActionResult<AntiCheatPage<TeacherViolationDto>>> GetAttemptViolations(
        Guid assignmentId, Guid attemptId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken cancellationToken = default)
        => Ok(await service.GetAttemptViolationsAsync(assignmentId, attemptId, page, pageSize, cancellationToken));

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<TeacherAssignmentListItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<TeacherAssignmentListItemResponse>>> GetByClass(
        [FromQuery] Guid classId,
        CancellationToken cancellationToken)
    {
        var assignments = await service.GetTeacherAssignmentsByClassAsync(classId, cancellationToken);

        var response = assignments.Select(assignment => new TeacherAssignmentListItemResponse(
            AssignmentId: assignment.AssignmentId,
            ClassId: assignment.ClassId,
            SessionId: assignment.SessionId,
            LessonId: assignment.LessonId,
            Title: assignment.Title,
            AssignmentType: assignment.AssignmentType,
            IsExam: assignment.IsExam,
            Description: assignment.Description,
            Deadline: assignment.Deadline,
            DurationMinutes: assignment.DurationMinutes,
            AllowLateSubmission: assignment.AllowLateSubmission,
            Status: assignment.Status,
            SubmittedCount: assignment.SubmittedCount,
            TotalStudentCount: assignment.TotalStudentCount,
            NeedsGradingCount: assignment.NeedsGradingCount,
            Session: assignment.Session is null
                ? null
                : new TeacherAssignmentSessionResponse(
                    SessionId: assignment.Session.SessionId,
                    StartDateTime: assignment.Session.StartDateTime,
                    EndDateTime: assignment.Session.EndDateTime,
                    Status: assignment.Session.Status,
                    Lesson: assignment.Session.Lesson is null
                        ? null
                        : new TeacherAssignmentSessionLessonResponse(
                            LessonId: assignment.Session.Lesson.LessonId,
                            LessonNumber: assignment.Session.Lesson.LessonNumber,
                            Title: assignment.Session.Lesson.Title)),
            ImportJobId: assignment.ImportJobId)).ToList();

        return Ok(response);
    }
}
