using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Analytics;
using TuteClass.Application.Services.Analytics.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

/// <summary>Teacher popup: overview, analysis, notes, assessment comment.</summary>
[Authorize]
[ApiController]
[Route("api/classes")]
public sealed class StudentAssessmentController(IStudentAssessmentService assessmentService) : ControllerBase
{
    public sealed record UpsertNoteRequest(string Title, string Content);

    [HttpGet("{classId:guid}/students/{studentId:guid}/overview")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(StudentOverviewDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<StudentOverviewDto>> GetOverview(
        Guid classId,
        Guid studentId,
        [FromQuery] string? from = null,
        [FromQuery] string? to = null,
        CancellationToken cancellationToken = default) =>
        Ok(await assessmentService.GetOverviewAsync(classId, studentId, from, to, cancellationToken));

    [HttpGet("{classId:guid}/students/{studentId:guid}/assignments/{assignmentId:guid}/analysis")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(AssignmentAnalysisDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AssignmentAnalysisDto>> GetAssignmentAnalysis(
        Guid classId,
        Guid studentId,
        Guid assignmentId,
        CancellationToken cancellationToken = default) =>
        Ok(await assessmentService.GetAssignmentAnalysisAsync(
            classId, studentId, assignmentId, cancellationToken));

    [HttpGet("{classId:guid}/students/{studentId:guid}/sessions")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(IReadOnlyList<StudentProgressSessionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<StudentProgressSessionDto>>> GetProgressSessions(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default) =>
        Ok(await assessmentService.GetProgressSessionsAsync(classId, studentId, cancellationToken));

    [HttpGet("{classId:guid}/students/{studentId:guid}/notes")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(StudentClassNotesListDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<StudentClassNotesListDto>> ListNotes(
        Guid classId,
        Guid studentId,
        [FromQuery] string? q = null,
        CancellationToken cancellationToken = default) =>
        Ok(await assessmentService.ListNotesAsync(classId, studentId, q, cancellationToken));

    [HttpPost("{classId:guid}/students/{studentId:guid}/notes")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(StudentClassNoteDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<StudentClassNoteDto>> CreateNote(
        Guid classId,
        Guid studentId,
        [FromBody] UpsertNoteRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await assessmentService.CreateNoteAsync(
            classId, studentId, new UpsertStudentClassNoteInput(request.Title, request.Content), cancellationToken);
        return CreatedAtAction(nameof(ListNotes), new { classId, studentId }, result);
    }

    [HttpPut("{classId:guid}/students/{studentId:guid}/notes/{noteId:guid}")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(StudentClassNoteDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<StudentClassNoteDto>> UpdateNote(
        Guid classId,
        Guid studentId,
        Guid noteId,
        [FromBody] UpsertNoteRequest request,
        CancellationToken cancellationToken = default) =>
        Ok(await assessmentService.UpdateNoteAsync(
            classId, studentId, noteId,
            new UpsertStudentClassNoteInput(request.Title, request.Content),
            cancellationToken));

    [HttpDelete("{classId:guid}/students/{studentId:guid}/notes/{noteId:guid}")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteNote(
        Guid classId,
        Guid studentId,
        Guid noteId,
        CancellationToken cancellationToken = default)
    {
        await assessmentService.DeleteNoteAsync(classId, studentId, noteId, cancellationToken);
        return NoContent();
    }

    [HttpPost("{classId:guid}/students/{studentId:guid}/assessment/comment")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(GenerateAssessmentCommentResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<GenerateAssessmentCommentResultDto>> GenerateComment(
        Guid classId,
        Guid studentId,
        [FromQuery] string? from = null,
        [FromQuery] string? to = null,
        [FromQuery] bool force = false,
        CancellationToken cancellationToken = default) =>
        Ok(await assessmentService.GenerateCommentAsync(
            classId, studentId, from, to, force, cancellationToken));

    /// <summary>
    /// Single "Nhận xét" button: overview + strengths/weaknesses. Regenerates only when the
    /// student's data changed; otherwise returns the saved review with <c>changed = false</c>.
    /// </summary>
    [HttpPost("{classId:guid}/students/{studentId:guid}/assessment/review")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(StudentReviewResult), StatusCodes.Status200OK)]
    public async Task<ActionResult<StudentReviewResult>> Review(
        Guid classId,
        Guid studentId,
        [FromQuery] string? from = null,
        [FromQuery] string? to = null,
        CancellationToken cancellationToken = default) =>
        Ok(await assessmentService.ReviewAsync(classId, studentId, from, to, cancellationToken));

    /// <summary>
    /// "Nhận xét cả lớp": queues a background AI review for every active student whose data changed.
    /// <c>queuedStudents = 0</c> (and not already running) means there is nothing new.
    /// </summary>
    [HttpPost("{classId:guid}/assessment/review")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ClassReviewResult), StatusCodes.Status200OK)]
    public async Task<ActionResult<ClassReviewResult>> ReviewClass(
        Guid classId,
        CancellationToken cancellationToken = default) =>
        Ok(await assessmentService.ReviewClassAsync(classId, cancellationToken));

    [HttpPost("{classId:guid}/students/{studentId:guid}/assessment/insights")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(StructuredAIInsightsResult), StatusCodes.Status200OK)]
    public async Task<ActionResult<StructuredAIInsightsResult>> GenerateInsights(
        Guid classId,
        Guid studentId,
        [FromQuery] string scope = "OVERVIEW",
        [FromQuery] string? targetRef = null,
        [FromQuery] string? from = null,
        [FromQuery] string? to = null,
        [FromQuery] bool force = false,
        CancellationToken cancellationToken = default) =>
        Ok(await assessmentService.GenerateInsightsAsync(
            classId, studentId, scope, targetRef, from, to, force, cancellationToken));
}
