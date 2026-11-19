using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.LearningPaths;
using TuteClass.Application.Services.LearningPaths;
using TuteClass.Application.Services.LearningPaths.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

/// <summary>
/// Teacher's knowledge cards ("Kho thẻ kiến thức"), reused by learning paths for flashcards, matching and
/// fill-in-the-blank. Docs: BackEnd/docs/LEARNING_PATH.md.
/// </summary>
[Authorize(Roles = RoleNames.Teacher)]
[ApiController]
[Route("api/learning-paths/knowledge-cards")]
public sealed class LearningKnowledgeCardsController(ILearningKnowledgeCardService cards) : ControllerBase
{
    /// <summary>Every knowledge node of the lesson with the teacher's cards on it.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(KnowledgeCardLessonDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<KnowledgeCardLessonDto>> GetLesson([FromQuery] Guid lessonNodeId, CancellationToken cancellationToken) =>
        Ok(await cards.GetLessonAsync(lessonNodeId, cancellationToken));

    [HttpPost]
    [ProducesResponseType(typeof(KnowledgeCardDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<KnowledgeCardDto>> Create([FromBody] KnowledgeCardRequest request, CancellationToken cancellationToken)
    {
        var card = await cards.CreateAsync(ToInput(request), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, card);
    }

    [HttpPut("{cardId:guid}")]
    [ProducesResponseType(typeof(KnowledgeCardDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<KnowledgeCardDto>> Update(
        Guid cardId, [FromBody] KnowledgeCardRequest request, CancellationToken cancellationToken) =>
        Ok(await cards.UpdateAsync(cardId, ToInput(request), cancellationToken));

    [HttpDelete("{cardId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid cardId, CancellationToken cancellationToken)
    {
        await cards.DeleteAsync(cardId, cancellationToken);
        return NoContent();
    }

    [HttpPost("approve")]
    [ProducesResponseType(typeof(int), StatusCodes.Status200OK)]
    public async Task<ActionResult<int>> Approve([FromBody] ApproveKnowledgeCardsRequest request, CancellationToken cancellationToken) =>
        Ok(await cards.ApproveAsync(request.CardIds ?? [], cancellationToken));

    /// <summary>AI drafts cards for the lesson (not approved yet). Can take up to a minute.</summary>
    [HttpPost("ai-draft")]
    [ProducesResponseType(typeof(KnowledgeCardDraftResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<KnowledgeCardDraftResultDto>> DraftWithAi(
        [FromBody] DraftKnowledgeCardsRequest request, CancellationToken cancellationToken) =>
        Ok(await cards.DraftWithAiAsync(request.LessonNodeId, cancellationToken));

    private static KnowledgeCardInput ToInput(KnowledgeCardRequest r) =>
        new(r.KnowledgeNodeId, r.Term, r.Definition, r.MatchText, r.BlankKeyword, r.Example, r.CommonMistake, r.Hint,
            r.IsApproved ?? true);
}
