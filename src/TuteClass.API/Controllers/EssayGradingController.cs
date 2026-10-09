using TuteClass.API.Contracts.EssayGrading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.EssayGrading;
using TuteClass.Application.Services.EssayGrading.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

[Authorize(Roles = RoleNames.Teacher)]
[ApiController]
public sealed class EssayGradingController(
    IEssayGradingService essayGradingService) : ControllerBase
{
    [HttpGet("api/v1/teacher-reference/attachments/{attachmentId:guid}/preview")]
    [ProducesResponseType(typeof(TeacherReferencePreview), StatusCodes.Status200OK)]
    public async Task<ActionResult<TeacherReferencePreview>> GetTeacherReferencePreview(Guid attachmentId, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await essayGradingService.GetTeacherReferencePreviewAsync(attachmentId, ct));
    }
    [HttpGet("api/v1/assignments/{assignmentId:guid}/questions/{questionId:guid}/teacher-reference")]
    [ProducesResponseType(typeof(TeacherReferenceState), StatusCodes.Status200OK)]
    public async Task<ActionResult<TeacherReferenceState>> GetTeacherReference(Guid assignmentId, Guid questionId, CancellationToken ct)
        => Ok(await essayGradingService.GetTeacherReferenceAsync(assignmentId, questionId, ct));

    [HttpPut("api/v1/assignments/{assignmentId:guid}/questions/{questionId:guid}/teacher-reference")]
    [ProducesResponseType(typeof(TeacherReferenceState), StatusCodes.Status200OK)]
    public async Task<ActionResult<TeacherReferenceState>> UpdateTeacherReference(Guid assignmentId, Guid questionId, [FromBody] UpdateTeacherReferenceRequest input, CancellationToken ct)
        => Ok(await essayGradingService.UpdateTeacherReferenceAsync(assignmentId, questionId, input.ToInput(), ct));

    [HttpPost("api/v1/assignments/{assignmentId:guid}/questions/{questionId:guid}/teacher-reference/attachments")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType(typeof(TeacherReferenceState), StatusCodes.Status200OK)]
    public async Task<ActionResult<TeacherReferenceState>> UploadTeacherReference(Guid assignmentId, Guid questionId,
        [FromForm] IFormFile file, [FromForm] int expectedVersion, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return Ok(await essayGradingService.UploadTeacherReferenceAsync(assignmentId, questionId, expectedVersion, stream, file.FileName, file.Length, ct));
    }

    [HttpPost("api/v1/assignments/{assignmentId:guid}/questions/{questionId:guid}/teacher-reference/extract")]
    [ProducesResponseType(typeof(TeacherReferenceState), StatusCodes.Status200OK)]
    public async Task<ActionResult<TeacherReferenceState>> ExtractTeacherReference(Guid assignmentId, Guid questionId, [FromBody] ReferenceVersionRequest input, CancellationToken ct)
        => Ok(await essayGradingService.ExtractTeacherReferenceAsync(assignmentId, questionId, input.ToInput(), ct));

    [HttpPost("api/v1/assignments/{assignmentId:guid}/questions/{questionId:guid}/teacher-reference/approve")]
    [ProducesResponseType(typeof(TeacherReferenceState), StatusCodes.Status200OK)]
    public async Task<ActionResult<TeacherReferenceState>> ApproveTeacherReference(Guid assignmentId, Guid questionId, [FromBody] ApproveTeacherReferenceRequest input, CancellationToken ct)
        => Ok(await essayGradingService.ApproveTeacherReferenceAsync(assignmentId, questionId, input.ToInput(), ct));

    // ==========================================
    // GROUP A: Submissions & Paper Answer OCR
    // ==========================================

    [HttpPost("api/v1/submissions/submit")]
    [HttpPost("api/submissions/submit")]
    [ProducesResponseType(typeof(StudentSubmissionResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<StudentSubmissionResultDto>> Submit(
        [FromBody] StudentSubmissionRequest input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.SubmitStudentAnswerAsync(input.ToInput(), cancellationToken);
        return Ok(result);
    }

    [HttpPost("api/v1/content_processing/ocr-student-answer")]
    [HttpPost("api/content-processing/ocr-student-answer")]
    [ProducesResponseType(typeof(OcrProcessResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<OcrProcessResultDto>> ProcessOcr(
        [FromBody] OcrProcessRequest input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.ProcessOcrAsync(input.ToInput(), cancellationToken);
        return Ok(result);
    }

    // ==========================================
    // GROUP B: Rubric Management (Barem)
    // ==========================================

    [HttpPost("api/v1/essay_grading/generate-rubric")]
    [HttpPost("api/essay-grading/generate-rubric")]
    [ProducesResponseType(typeof(RubricDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<RubricDto>> GenerateRubric(
        [FromBody] GenerateRubricRequest input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.GenerateRubricAsync(input.ToInput(), cancellationToken);
        return Ok(result);
    }

    [HttpPost("api/v1/rubrics/generate-batch")]
    [HttpPost("api/rubrics/generate-batch")]
    [ProducesResponseType(typeof(BatchRubricGenerateResultDto), StatusCodes.Status202Accepted)]
    public async Task<ActionResult<BatchRubricGenerateResultDto>> GenerateRubricsBatch(
        [FromBody] BatchRubricGenerateRequest input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.GenerateRubricsBatchAsync(input.ToInput(), cancellationToken);
        return Accepted(result);
    }

    [HttpPost("api/v1/rubrics")]
    [HttpPost("api/rubrics")]
    [ProducesResponseType(typeof(RubricDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<RubricDto>> CreateRubric(
        [FromBody] SaveRubricRequest input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.SaveRubricAsync(input.ToInput(), cancellationToken);
        return Ok(result);
    }

    [HttpPut("api/v1/rubrics/{id:guid}")]
    [HttpPut("api/rubrics/{id:guid}")]
    [ProducesResponseType(typeof(RubricDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<RubricDto>> UpdateRubric(
        [FromRoute] Guid id,
        [FromBody] SaveRubricRequest input,
        CancellationToken cancellationToken)
    {
        var saveInput = input.ToInput() with { RubricId = id };
        var result = await essayGradingService.SaveRubricAsync(saveInput, cancellationToken);
        return Ok(result);
    }

    [HttpGet("api/v1/rubrics/{id:guid}")]
    [HttpGet("api/rubrics/{id:guid}")]
    [ProducesResponseType(typeof(RubricDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RubricDto>> GetRubricById(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.GetRubricByIdAsync(id, cancellationToken);
        if (result is null) return NotFound(new { Message = $"Rubric with ID '{id}' not found." });
        return Ok(result);
    }

    [HttpGet("api/v1/rubrics")]
    [HttpGet("api/rubrics")]
    [ProducesResponseType(typeof(RubricDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RubricDto>> GetRubric(
        [FromQuery] Guid assignmentId,
        [FromQuery] Guid? questionId,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.GetRubricAsync(assignmentId, questionId, cancellationToken);
        if (result is null) return NotFound(new { Message = "Rubric not found for the specified assignment/question." });
        return Ok(result);
    }

    [HttpPost("api/v1/rubrics/{id:guid}/confirm-and-regrade")]
    [HttpPost("api/rubrics/{id:guid}/confirm-and-regrade")]
    [ProducesResponseType(typeof(ConfirmRubricResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ConfirmRubricResultDto>> ConfirmAndRegrade(
        [FromRoute] Guid id,
        [FromBody] ConfirmRubricRequest? request,
        CancellationToken cancellationToken)
    {
        var applyRegrade = request?.ApplyRegrade ?? false;
        var input = new ConfirmRubricInput(RubricId: id, ApplyRegrade: applyRegrade);
        var result = await essayGradingService.ConfirmAndRegradeAsync(input, cancellationToken);
        return Ok(result);
    }

    // ==========================================
    // GROUP C: Essay Grading Actions
    // ==========================================

    // Action 1: Chấm 1 câu cụ thể (Sync 1-2s)
    [HttpPost("api/v1/essay_grading/evaluate-single-question")]
    [HttpPost("api/essay-grading/evaluate-single-question")]
    [ProducesResponseType(typeof(SingleQuestionEvaluationResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<SingleQuestionEvaluationResultDto>> EvaluateSingleQuestion(
        [FromBody] EvaluateSingleQuestionRequest input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.EvaluateSingleQuestionAsync(input.ToInput(), cancellationToken);
        return Ok(result);
    }

    // Action 2: Chấm toàn bộ câu của 1 học sinh (Sync)
    [HttpPost("api/v1/essay_grading/grade-submission")]
    [HttpPost("api/essay-grading/grade-submission")]
    [ProducesResponseType(typeof(SubmissionEvaluationResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<SubmissionEvaluationResultDto>> GradeSubmission(
        [FromBody] GradeSubmissionRequest input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.GradeSubmissionAsync(input.ToInput(), cancellationToken);
        return Ok(result);
    }

    // Action 3: Chấm hàng loạt cả lớp (Async via Queue/Background)
    [HttpPost("api/v1/essay_grading/batch-grade-job")]
    [HttpPost("api/essay-grading/batch-grade-job")]
    [ProducesResponseType(typeof(BatchGradeJobStatusDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchGradeJobStatusDto>> StartBatchGradeJob(
        [FromBody] StartBatchGradeJobRequest input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.StartBatchGradeJobAsync(input.ToInput(), cancellationToken);
        return Ok(result);
    }

    // Theo dõi tiến độ chấm hàng loạt real-time
    [HttpGet("api/v1/essay_grading/batch-grade-job/{jobId:guid}")]
    [HttpGet("api/essay-grading/batch-grade-job/{jobId:guid}")]
    [ProducesResponseType(typeof(BatchGradeJobStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BatchGradeJobStatusDto>> GetBatchJobStatus(
        [FromRoute] Guid jobId,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.GetBatchJobStatusAsync(jobId, cancellationToken);
        if (result is null) return NotFound(new { Message = $"Batch job '{jobId}' not found." });
        return Ok(result);
    }

    // Công bố điểm cho học sinh
    [HttpPost("api/v1/essay_grading/publish-grades")]
    [HttpPost("api/essay-grading/publish-grades")]
    [ProducesResponseType(typeof(PublishGradesResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PublishGradesResultDto>> PublishGrades(
        [FromBody] PublishGradesRequest input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.PublishGradesAsync(input.ToInput(), cancellationToken);
        return Ok(result);
    }
}
