using TuteClass.API.Contracts.Assignments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

[Authorize(Roles = RoleNames.Teacher)]
[ApiController]
[Route("api/teacher/grading")]
public sealed class TeacherGradingController(IAssignmentService assignmentService) : ControllerBase
{
    /// <summary>
    /// Action 1: On-demand AI Evaluation for a Single Essay Question
    /// </summary>
    [HttpPost("attempts/{attemptId:guid}/questions/{questionId:guid}/evaluate-ai")]
    [ProducesResponseType(typeof(SingleQuestionAiEvaluationResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SingleQuestionAiEvaluationResultDto>> EvaluateSingleQuestionWithAi(
        [FromRoute] Guid attemptId,
        [FromRoute] Guid questionId,
        CancellationToken cancellationToken)
    {
        var result = await assignmentService.EvaluateSingleQuestionWithAiAsync(
            attemptId, questionId, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Action 2: On-demand AI Evaluation for All Essay Questions in a Student Submission
    /// </summary>
    [HttpPost("attempts/{attemptId:guid}/evaluate-all-ai")]
    [ProducesResponseType(typeof(SubmissionAiEvaluationResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SubmissionAiEvaluationResultDto>> EvaluateSubmissionQuestionsWithAi(
        [FromRoute] Guid attemptId,
        CancellationToken cancellationToken)
    {
        var result = await assignmentService.EvaluateSubmissionQuestionsWithAiAsync(
            attemptId, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Action 3: Trigger Background Batch AI Grading for All Submissions in an Assignment
    /// </summary>
    [HttpPost("assignments/{assignmentId:guid}/batch-grade-ai")]
    [ProducesResponseType(typeof(BatchClassAiGradingResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BatchClassAiGradingResultDto>> BatchGradeClassWithAi(
        [FromRoute] Guid assignmentId,
        CancellationToken cancellationToken)
    {
        var result = await assignmentService.BatchGradeClassWithAiAsync(
            assignmentId, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Teacher confirms/overrides grade and feedback for a specific answer
    /// </summary>
    [HttpPut("attempts/{attemptId:guid}/questions/{questionId:guid}/confirm")]
    [ProducesResponseType(typeof(StudentSavedAnswerDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentSavedAnswerDto>> ConfirmGradeAnswer(
        [FromRoute] Guid attemptId,
        [FromRoute] Guid questionId,
        [FromBody] ConfirmGradeAnswerRequest request,
        CancellationToken cancellationToken)
    {
        var result = await assignmentService.ConfirmGradeAnswerAsync(
            attemptId,
            questionId,
            new ConfirmGradeAnswerInput(
                request.FinalScore,
                request.FeedbackComment,
                request.GradedBy,
                request.ConfirmErrorClassifications,
                request.AiFeedbackJson),
            cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Teacher finalizes the attempt grading and computes total score
    /// </summary>
    [HttpPut("attempts/{attemptId:guid}/finalize")]
    [ProducesResponseType(typeof(StudentAttemptResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentAttemptResultDto>> FinalizeAttemptGrading(
        [FromRoute] Guid attemptId,
        CancellationToken cancellationToken)
    {
        var result = await assignmentService.FinalizeAttemptGradingAsync(
            attemptId, cancellationToken);
        return Ok(result);
    }
}
