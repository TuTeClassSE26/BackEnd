using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.Assignments;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

[Authorize(Roles = RoleNames.Teacher)]
[ApiController]
[Route("api/assignments")]
public sealed class AssignmentsController(IAssignmentService service) : ControllerBase
{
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

    [HttpGet("{assignmentId:guid}/grading")]
    [ProducesResponseType(typeof(TeacherAssignmentGradingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TeacherAssignmentGradingDto>> GetGrading(
        [FromRoute] Guid assignmentId,
        CancellationToken cancellationToken)
        => Ok(await service.GetTeacherGradingAsync(assignmentId, cancellationToken));

    [HttpPut("{assignmentId:guid}/attempts/{attemptId:guid}/grades")]
    [ProducesResponseType(typeof(TeacherAttemptGradeResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TeacherAttemptGradeResultDto>> SaveAttemptGrades(
        [FromRoute] Guid assignmentId,
        [FromRoute] Guid attemptId,
        [FromBody] SaveTeacherAttemptGradesRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.SaveTeacherAttemptGradesAsync(
            assignmentId,
            attemptId,
            new SaveTeacherAttemptGradesInput(
                GeneralComment: request.GeneralComment,
                QuestionGrades: (request.QuestionGrades ?? [])
                    .Select(item => new SaveTeacherQuestionGradeInput(item.QuestionId, item.Score, item.Comment))
                    .ToList(),
                ExpectedVersion: request.ExpectedVersion),
            cancellationToken);

        return Ok(result);
    }

    [HttpPost("{assignmentId:guid}/unpublish")]
    [ProducesResponseType(typeof(UnpublishExamResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UnpublishExamResultDto>> Unpublish(
        [FromRoute] Guid assignmentId,
        CancellationToken cancellationToken)
        => Ok(await service.UnpublishExamAsync(assignmentId, cancellationToken));

    [HttpGet("{assignmentId:guid}/attempts/{attemptId:guid}/questions/{questionId:guid}/attachments/{attachmentId:guid}/annotations")]
    [ProducesResponseType(typeof(AttemptAnnotationSnapshotDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AttemptAnnotationSnapshotDto>> GetAnnotations(
        [FromRoute] Guid assignmentId,
        [FromRoute] Guid attemptId,
        [FromRoute] Guid questionId,
        [FromRoute] Guid attachmentId,
        CancellationToken cancellationToken)
        => Ok(await service.GetAttemptAnnotationsAsync(
            assignmentId, attemptId, questionId, attachmentId, cancellationToken));

    [HttpPut("{assignmentId:guid}/attempts/{attemptId:guid}/questions/{questionId:guid}/attachments/{attachmentId:guid}/annotations")]
    [ProducesResponseType(typeof(AttemptAnnotationSnapshotDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AttemptAnnotationSnapshotDto>> SaveAnnotations(
        [FromRoute] Guid assignmentId,
        [FromRoute] Guid attemptId,
        [FromRoute] Guid questionId,
        [FromRoute] Guid attachmentId,
        [FromBody] SaveAttemptAnnotationsRequest request,
        CancellationToken cancellationToken)
        => Ok(await service.SaveAttemptAnnotationsAsync(
            assignmentId,
            attemptId,
            questionId,
            attachmentId,
            new SaveAttemptAnnotationsInput(
                request.ExpectedRevision,
                (request.Layers ?? [])
                    .Select(layer => new AttemptAnnotationLayerDto(layer.LayerKey, layer.PageIndex, layer.Annotations))
                    .ToList()),
            cancellationToken));

    [HttpGet("{assignmentId:guid}/attempts/{attemptId:guid}/questions/{questionId:guid}/attachments/{attachmentId:guid}/docx-preview")]
    [ProducesResponseType(typeof(DocxStructuredPreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DocxStructuredPreviewDto>> GetDocxPreview(
        [FromRoute] Guid assignmentId,
        [FromRoute] Guid attemptId,
        [FromRoute] Guid questionId,
        [FromRoute] Guid attachmentId,
        CancellationToken cancellationToken)
        => Ok(await service.GetAttemptDocxPreviewAsync(
            assignmentId, attemptId, questionId, attachmentId, cancellationToken));
}
