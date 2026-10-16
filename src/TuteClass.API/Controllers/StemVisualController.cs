using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

[Authorize(Roles = RoleNames.Teacher)]
[ApiController]
[Route("api/exam-imports/{jobId:guid}/questions/{questionId:guid}/visuals")]
public sealed class StemVisualController(IStemVisualService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(VisualReviewDto), 200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(401)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    [ProducesResponseType(422)]
    public async Task<ActionResult<VisualReviewDto>> Review(Guid jobId, Guid questionId, CancellationToken ct)
        => Ok(await service.GetReviewAsync(jobId, questionId, ct));

    [HttpPost("confirm-question")]
    [ProducesResponseType(typeof(VisualReviewDto), 200)]
    [ProducesResponseType(409)]
    public async Task<ActionResult<VisualReviewDto>> ConfirmQuestion(Guid jobId, Guid questionId,
        [FromBody] VisualConfirmQuestionRequest request, CancellationToken ct)
    {
        await service.ConfirmQuestionAsync(jobId, questionId, request.ToInput(), ct);
        return Ok(await service.GetReviewAsync(jobId, questionId, ct));
    }

    [HttpPost("confirm-and-regenerate")]
    [ProducesResponseType(typeof(VisualReviewDto), 200)]
    [ProducesResponseType(409)]
    public async Task<ActionResult<VisualReviewDto>> ConfirmAndRegenerate(Guid jobId, Guid questionId,
        [FromBody] VisualConfirmAndRegenerateRequest request, CancellationToken ct)
    {
        await service.ConfirmQuestionAndRegenerateAsync(jobId, questionId, request.ToInput(), request.IdempotencyKey, ct);
        return Ok(await service.GetReviewAsync(jobId, questionId, ct));
    }

    [HttpPost("regenerate")]
    [ProducesResponseType(typeof(VisualReservationDto), 202)]
    [ProducesResponseType(400)]
    [ProducesResponseType(401)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    [ProducesResponseType(422)]
    public async Task<ActionResult> Regenerate(Guid jobId, Guid questionId, [FromBody] VisualRegenerateRequest request, CancellationToken ct)
    {
        var operationId = await service.RegenerateAsync(jobId, questionId, request.ToInput(), ct);
        return Accepted(await service.GetReservationAsync(jobId, questionId, operationId, ct));
    }

    [HttpPost("approve")]
    [ProducesResponseType(typeof(VisualReviewDto), 200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(401)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    [ProducesResponseType(422)]
    public async Task<ActionResult> Approve(Guid jobId, Guid questionId, [FromBody] VisualSelectionRequest request, CancellationToken ct)
    {
        await service.ApproveAsync(jobId, questionId, request.ToInput(), ct);
        return Ok(await service.GetReviewAsync(jobId, questionId, ct));
    }

    [HttpPost("cancel")]
    [ProducesResponseType(204)]
    [ProducesResponseType(400)]
    [ProducesResponseType(401)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    [ProducesResponseType(422)]
    public async Task<ActionResult> Cancel(Guid jobId, Guid questionId, [FromBody] VisualSelectionRequest request, CancellationToken ct)
    {
        await service.CancelAsync(jobId, questionId, request.ToInput(), ct);
        return NoContent();
    }

    [HttpPost("reject")]
    [ProducesResponseType(typeof(VisualReviewDto), 200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(401)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    [ProducesResponseType(422)]
    public async Task<ActionResult> Reject(Guid jobId, Guid questionId, [FromBody] VisualSelectionRequest request, CancellationToken ct)
    {
        await service.RejectAsync(jobId, questionId, request.ToInput(), ct);
        return Ok(await service.GetReviewAsync(jobId, questionId, ct));
    }

    [HttpPost("remove")]
    [ProducesResponseType(204)]
    [ProducesResponseType(400)]
    [ProducesResponseType(401)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    [ProducesResponseType(409)]
    [ProducesResponseType(422)]
    public async Task<ActionResult> Remove(Guid jobId, Guid questionId, [FromBody] VisualSelectionRequest request, CancellationToken ct)
    {
        await service.RemoveOptionalAsync(jobId, questionId, request.ToInput(), ct);
        return NoContent();
    }
}
