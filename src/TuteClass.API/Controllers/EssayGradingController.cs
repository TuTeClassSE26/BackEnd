using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.EssayGrading;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.API.Controllers;

[ApiController]
public sealed class EssayGradingController(
    IEssayGradingService essayGradingService,
    IAssignmentService assignmentService) : ControllerBase
{
    // ==========================================
    // GROUP A: Submissions & Paper Answer OCR
    // ==========================================

    [HttpPost("api/v1/submissions/submit")]
    [HttpPost("api/submissions/submit")]
    [ProducesResponseType(typeof(StudentSubmissionResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<StudentSubmissionResultDto>> Submit(
        [FromBody] StudentSubmissionInput input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.SubmitStudentAnswerAsync(input, cancellationToken);
        return Ok(result);
    }

    [HttpPost("api/v1/content_processing/ocr-student-answer")]
    [HttpPost("api/content-processing/ocr-student-answer")]
    [ProducesResponseType(typeof(OcrProcessResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<OcrProcessResultDto>> ProcessOcr(
        [FromBody] OcrProcessInput input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.ProcessOcrAsync(input, cancellationToken);
        return Ok(result);
    }

    // ==========================================
    // GROUP B: Rubric Management (Barem)
    // ==========================================

    [HttpPost("api/v1/essay_grading/generate-rubric")]
    [HttpPost("api/essay-grading/generate-rubric")]
    [ProducesResponseType(typeof(RubricDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<RubricDto>> GenerateRubric(
        [FromBody] GenerateRubricInput input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.GenerateRubricAsync(input, cancellationToken);
        return Ok(result);
    }

    [HttpPost("api/v1/rubrics/generate-batch")]
    [HttpPost("api/rubrics/generate-batch")]
    [ProducesResponseType(typeof(BatchRubricGenerateResultDto), StatusCodes.Status202Accepted)]
    public async Task<ActionResult<BatchRubricGenerateResultDto>> GenerateRubricsBatch(
        [FromBody] BatchRubricGenerateInput input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.GenerateRubricsBatchAsync(input, cancellationToken);
        return Accepted(result);
    }

    [HttpPost("api/v1/rubrics")]
    [HttpPost("api/rubrics")]
    [ProducesResponseType(typeof(RubricDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<RubricDto>> CreateRubric(
        [FromBody] SaveRubricInput input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.SaveRubricAsync(input, cancellationToken);
        return Ok(result);
    }

    [HttpPut("api/v1/rubrics/{id:guid}")]
    [HttpPut("api/rubrics/{id:guid}")]
    [ProducesResponseType(typeof(RubricDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<RubricDto>> UpdateRubric(
        [FromRoute] Guid id,
        [FromBody] SaveRubricInput input,
        CancellationToken cancellationToken)
    {
        var saveInput = input with { RubricId = id };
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
        var result = await essayGradingService.GetRubricAsync(id, null, cancellationToken);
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
        [FromBody] EvaluateSingleQuestionInput input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.EvaluateSingleQuestionAsync(input, cancellationToken);
        return Ok(result);
    }

    // Action 2: Chấm toàn bộ câu của 1 học sinh (Sync)
    [HttpPost("api/v1/essay_grading/grade-submission")]
    [HttpPost("api/essay-grading/grade-submission")]
    [ProducesResponseType(typeof(SubmissionEvaluationResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<SubmissionEvaluationResultDto>> GradeSubmission(
        [FromBody] GradeSubmissionInput input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.GradeSubmissionAsync(input, cancellationToken);
        return Ok(result);
    }

    // Action 3: Chấm hàng loạt cả lớp (Async via Queue/Background)
    [HttpPost("api/v1/essay_grading/batch-grade-job")]
    [HttpPost("api/essay-grading/batch-grade-job")]
    [ProducesResponseType(typeof(BatchGradeJobStatusDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchGradeJobStatusDto>> StartBatchGradeJob(
        [FromBody] StartBatchGradeJobInput input,
        CancellationToken cancellationToken)
    {
        // Delegate to the real implementation in IAssignmentService which handles
        // image attachments, OCR, presigned URLs, and Outbox dispatch correctly.
        var batchResult = await assignmentService.BatchGradeClassWithAiAsync(
            input.AssignmentId, cancellationToken);

        // Wrap into a job-tracking DTO for the Frontend polling contract.
        var result = await essayGradingService.CreateJobStatusAsync(
            input.AssignmentId, batchResult.TotalSubmissionsQueued, cancellationToken);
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
        [FromBody] PublishGradesInput input,
        CancellationToken cancellationToken)
    {
        var result = await essayGradingService.PublishGradesAsync(input, cancellationToken);
        return Ok(result);
    }
}

public sealed record ConfirmRubricRequest(bool ApplyRegrade = false);
