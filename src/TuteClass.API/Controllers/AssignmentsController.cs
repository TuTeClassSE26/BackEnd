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
    [HttpGet("bank")]
    public async Task<ActionResult<AssignmentBankPage>> GetBank([FromQuery] Guid? folderId,
        [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] Guid? forClassId = null,
        CancellationToken cancellationToken = default)
        => Ok(await service.GetAssignmentBankAsync(folderId, search, page, pageSize, forClassId, cancellationToken));

    [HttpGet("folders")]
    public async Task<ActionResult<AssignmentFolderListing>> GetFolders([FromQuery] Guid? parentFolderId, CancellationToken cancellationToken)
        => Ok(await service.GetAssignmentFoldersAsync(parentFolderId, cancellationToken));

    [HttpPost("folders")]
    public async Task<ActionResult<AssignmentFolderDto>> CreateFolder([FromBody] CreateAssignmentFolderRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await service.CreateAssignmentFolderAsync(request.Name, request.ParentFolderId, cancellationToken));

    [HttpPatch("folders/{folderId:guid}")]
    public async Task<ActionResult<AssignmentFolderDto>> RenameFolder(Guid folderId, [FromBody] RenameAssignmentFolderRequest request, CancellationToken cancellationToken)
        => Ok(await service.RenameAssignmentFolderAsync(folderId, request.Name, request.ExpectedVersion, cancellationToken));

    [HttpPatch("folders/{folderId:guid}/parent")]
    public async Task<ActionResult<AssignmentFolderDto>> MoveFolder(Guid folderId, [FromBody] MoveAssignmentFolderRequest request, CancellationToken cancellationToken)
        => Ok(await service.MoveAssignmentFolderAsync(folderId, request.ParentFolderId, request.ExpectedVersion, cancellationToken));

    [HttpPatch("{assignmentId:guid}/folder")]
    public async Task<ActionResult<BankAssignmentDto>> MoveBankAssignment(Guid assignmentId, [FromBody] MoveBankAssignmentRequest request, CancellationToken cancellationToken)
        => Ok(await service.MoveBankAssignmentAsync(assignmentId, request.FolderId, request.ExpectedVersion, cancellationToken));

    /// <summary>A bank assignment with its questions and answers, and every time it was given again.</summary>
    [HttpGet("{assignmentId:guid}/bank")]
    public async Task<ActionResult<BankAssignmentDetailDto>> GetBankAssignment(Guid assignmentId, CancellationToken cancellationToken)
        => Ok(await service.GetBankAssignmentDetailAsync(assignmentId, cancellationToken));

    /// <summary>Classes of the teacher with the same subject and grade, and their upcoming scheduled sessions.</summary>
    [HttpGet("{assignmentId:guid}/reuse-targets")]
    public async Task<ActionResult<IReadOnlyList<BankReuseTargetDto>>> GetReuseTargets(Guid assignmentId, CancellationToken cancellationToken)
        => Ok(await service.GetBankReuseTargetsAsync(assignmentId, cancellationToken));

    /// <summary>A draft (import job in review) made from the bank assignment: the teacher edits it, then publishes it.</summary>
    [HttpPost("{assignmentId:guid}/bank-draft")]
    public async Task<ActionResult<BankDraftDto>> CreateBankDraft(Guid assignmentId, [FromBody] CreateBankDraftRequest request,
        CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await service.CreateBankDraftAsync(assignmentId,
            new CreateBankDraftInput(request.SessionId, request.Title), cancellationToken));

    /// <summary>Gives the bank assignment again: a published copy in the chosen session.</summary>
    [HttpPost("{assignmentId:guid}/reuse")]
    public async Task<ActionResult<ReusedAssignmentDto>> Reuse(Guid assignmentId, [FromBody] ReuseBankAssignmentRequest request,
        CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await service.ReuseBankAssignmentAsync(assignmentId,
            new ReuseBankAssignmentInput(request.SessionId, request.Deadline, request.DurationMinutes, request.Title), cancellationToken));

    /// <summary>Takes the assignment out of the bank; it stays in its class with attempts and grades.</summary>
    [HttpDelete("{assignmentId:guid}/bank")]
    public async Task<ActionResult<BankAssignmentDto>> RemoveFromBank(Guid assignmentId, [FromQuery] Guid expectedVersion,
        CancellationToken cancellationToken)
        => Ok(await service.RemoveBankAssignmentAsync(assignmentId, expectedVersion, cancellationToken));

    [HttpDelete("folders/{folderId:guid}")]
    public async Task<ActionResult<DeleteAssignmentFolderResult>> DeleteFolder(Guid folderId,
        [FromQuery] string mode, [FromQuery] Guid expectedVersion, CancellationToken cancellationToken)
        => Ok(await service.DeleteAssignmentFolderAsync(folderId, mode, expectedVersion, cancellationToken));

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

    [HttpGet("{assignmentId:guid}/attempts/{attemptId:guid}/questions/{questionId:guid}/attachments/{attachmentId:guid}/file")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAttachmentFile(
        [FromRoute] Guid assignmentId,
        [FromRoute] Guid attemptId,
        [FromRoute] Guid questionId,
        [FromRoute] Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var file = await service.GetAttemptAttachmentFileAsync(
            assignmentId, attemptId, questionId, attachmentId, cancellationToken);
        return File(file.Content, file.ContentType);
    }
}
