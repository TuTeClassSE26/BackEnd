using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.LearningPaths;
using TuteClass.Application.Services.LearningPaths;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

/// <summary>Personal learning paths. Docs: BackEnd/docs/LEARNING_PATH.md.</summary>
[Authorize]
[ApiController]
[Route("api")]
public sealed class LearningPathsController(ILearningPathService learningPathService) : ControllerBase
{
    /// <summary>Runs an activity edit on a template's activities when the route carries a template id.</summary>
    private Task<T> InScope<T>(Guid? templateId, Func<Task<T>> call, CancellationToken cancellationToken) =>
        templateId is { } id ? learningPathService.InTemplateScopeAsync(id, call, cancellationToken) : call();

    // ── Teacher ─────────────────────────────────────────────────────────────

    [HttpGet("classes/{classId:guid}/students/{studentId:guid}/learning-paths/suggestion")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathSuggestionDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathSuggestionDto>> GetSuggestion(
        Guid classId,
        Guid studentId,
        [FromQuery] List<Guid>? nodeIds,
        CancellationToken cancellationToken) =>
        Ok(await learningPathService.GetSuggestionAsync(classId, studentId, nodeIds, cancellationToken));

    [HttpGet("classes/{classId:guid}/students/{studentId:guid}/learning-paths")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(IReadOnlyList<LearningPathSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LearningPathSummaryDto>>> ListForStudent(
        Guid classId, Guid studentId, CancellationToken cancellationToken) =>
        Ok(await learningPathService.ListForStudentAsync(classId, studentId, cancellationToken));

    [HttpPost("classes/{classId:guid}/students/{studentId:guid}/learning-paths")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<LearningPathDetailDto>> Create(
        Guid classId,
        Guid studentId,
        [FromBody] CreateLearningPathRequest request,
        CancellationToken cancellationToken)
    {
        var result = await learningPathService.CreateAsync(
            classId,
            studentId,
            new CreateLearningPathInput(
                request.Title, request.Description, request.NodeIds ?? [], request.Goal,
                request.StartDate, request.Weeks, request.Weekdays ?? [], request.SessionMinutes, request.IncludePreTest),
            cancellationToken);
        return CreatedAtAction(nameof(GetForTeacher), new { learningPathId = result.Summary.LearningPathId }, result);
    }

    /// <summary>All paths of the current teacher with each student's progress. Filters: classId, status.</summary>
    [HttpGet("learning-paths")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(IReadOnlyList<LearningPathTrackingDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LearningPathTrackingDto>>> ListForTeacher(
        [FromQuery] Guid? classId, [FromQuery] string? status, CancellationToken cancellationToken) =>
        Ok(await learningPathService.ListForTeacherAsync(classId, status, cancellationToken));

    [HttpGet("learning-paths/{learningPathId:guid}")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathDetailDto>> GetForTeacher(Guid learningPathId, CancellationToken cancellationToken) =>
        Ok(await learningPathService.GetForTeacherAsync(learningPathId, cancellationToken));

    [HttpPost("learning-paths/{learningPathId:guid}/ai-enrich")]
    [HttpPost("learning-path-templates/{templateId:guid}/ai-enrich")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathDetailDto>> EnrichWithAi(Guid learningPathId, CancellationToken cancellationToken, Guid? templateId = null) =>
        Ok(await InScope(templateId, () => learningPathService.EnrichWithAiAsync(learningPathId, cancellationToken), cancellationToken));

    [HttpPost("learning-paths/{learningPathId:guid}/ai-hints")]
    [HttpPost("learning-path-templates/{templateId:guid}/ai-hints")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathAiFillResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathAiFillResultDto>> GenerateHints(Guid learningPathId, CancellationToken cancellationToken, Guid? templateId = null) =>
        Ok(await InScope(templateId, () => learningPathService.GenerateHintsWithAiAsync(learningPathId, cancellationToken), cancellationToken));

    [HttpPost("learning-paths/{learningPathId:guid}/ai-fill-questions")]
    [HttpPost("learning-path-templates/{templateId:guid}/ai-fill-questions")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathAiFillResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathAiFillResultDto>> FillQuestions(Guid learningPathId, CancellationToken cancellationToken, Guid? templateId = null) =>
        Ok(await InScope(templateId, () => learningPathService.FillMissingQuestionsWithAiAsync(learningPathId, cancellationToken), cancellationToken));

    [HttpPatch("learning-paths/activities/{activityId:guid}")]
    [HttpPatch("learning-path-templates/{templateId:guid}/activities/{activityId:guid}")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathDetailDto>> UpdateActivity(
        Guid activityId, [FromBody] UpdateLearningActivityRequest request, CancellationToken cancellationToken, Guid? templateId = null) =>
        Ok(await InScope(templateId, () => learningPathService.UpdateActivityAsync(
            activityId,
            new UpdateLearningActivityInput(
                request.Title, request.Instructions, request.PassThresholdPercent, request.MaxAttempts,
                request.HintsAllowed, request.EstimatedMinutes, request.RequestedItemCount),
            cancellationToken), cancellationToken));

    [HttpPost("learning-paths/activities/{activityId:guid}/questions/replace")]
    [HttpPost("learning-path-templates/{templateId:guid}/activities/{activityId:guid}/questions/replace")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathDetailDto>> ReplaceQuestions(
        Guid activityId, [FromBody] ReplaceQuestionsRequest request, CancellationToken cancellationToken, Guid? templateId = null) =>
        Ok(await InScope(templateId, () => learningPathService.ReplaceQuestionsAsync(
            activityId, request.QuestionIds, request.Refill ?? true, cancellationToken), cancellationToken));

    [HttpGet("learning-paths/activities/{activityId:guid}/bank")]
    [HttpGet("learning-path-templates/{templateId:guid}/activities/{activityId:guid}/bank")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ActivityBankDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ActivityBankDto>> GetActivityBank(Guid activityId, CancellationToken cancellationToken, Guid? templateId = null) =>
        Ok(await InScope(templateId, () => learningPathService.GetActivityBankAsync(activityId, cancellationToken), cancellationToken));

    [HttpPost("learning-paths/activities/{activityId:guid}/questions/add")]
    [HttpPost("learning-path-templates/{templateId:guid}/activities/{activityId:guid}/questions/add")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathDetailDto>> AddBankQuestions(
        Guid activityId, [FromBody] AddBankQuestionsRequest request, CancellationToken cancellationToken, Guid? templateId = null) =>
        Ok(await InScope(templateId, () => learningPathService.AddBankQuestionsAsync(activityId, request.BankQuestionIds ?? [], cancellationToken), cancellationToken));

    [HttpPost("learning-paths/activities/{activityId:guid}/questions/fill-from-bank")]
    [HttpPost("learning-path-templates/{templateId:guid}/activities/{activityId:guid}/questions/fill-from-bank")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(BankFillResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BankFillResultDto>> FillActivityFromBank(Guid activityId, CancellationToken cancellationToken, Guid? templateId = null) =>
        Ok(await InScope(templateId, () => learningPathService.FillActivityFromBankAsync(activityId, cancellationToken), cancellationToken));

    [HttpPost("learning-paths/{learningPathId:guid}/fill-from-bank")]
    [HttpPost("learning-path-templates/{templateId:guid}/fill-from-bank")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(BankFillResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BankFillResultDto>> FillPathFromBank(Guid learningPathId, CancellationToken cancellationToken, Guid? templateId = null) =>
        Ok(await InScope(templateId, () => learningPathService.FillPathFromBankAsync(learningPathId, cancellationToken), cancellationToken));

    [HttpPut("learning-paths/activities/{activityId:guid}/flashcards")]
    [HttpPut("learning-path-templates/{templateId:guid}/activities/{activityId:guid}/flashcards")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathDetailDto>> SetFlashcards(
        Guid activityId, [FromBody] SetFlashcardsRequest request, CancellationToken cancellationToken, Guid? templateId = null) =>
        Ok(await InScope(templateId, () => learningPathService.SetFlashcardsAsync(
            activityId,
            (request.Cards ?? []).Select(c => new FlashcardInput(
                c.KnowledgeNodeId, c.Front, c.Back, c.Example, c.CommonMistake, c.Hint, c.Keyword, c.SourceCardId)).ToList(),
            cancellationToken), cancellationToken));

    [HttpPut("learning-paths/activities/{activityId:guid}/matching")]
    [HttpPut("learning-path-templates/{templateId:guid}/activities/{activityId:guid}/matching")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathDetailDto>> SetMatching(
        Guid activityId, [FromBody] SetMatchingRequest request, CancellationToken cancellationToken, Guid? templateId = null) =>
        Ok(await InScope(templateId, () => learningPathService.SetMatchingAsync(
            activityId,
            (request.Pairs ?? []).Select(p => new MatchingPairInput(p.KnowledgeNodeId, p.Left, p.Right, p.SourceCardId)).ToList(),
            cancellationToken), cancellationToken));

    [HttpPut("learning-paths/activities/{activityId:guid}/questions/{questionId:guid}/match-text")]
    [HttpPut("learning-path-templates/{templateId:guid}/activities/{activityId:guid}/questions/{questionId:guid}/match-text")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathDetailDto>> SetQuestionMatchText(
        Guid activityId, Guid questionId, [FromBody] SetMatchTextRequest request, CancellationToken cancellationToken, Guid? templateId = null) =>
        Ok(await InScope(templateId, () => learningPathService.SetQuestionMatchTextAsync(activityId, questionId, request.MatchText, cancellationToken), cancellationToken));

    /// <summary>Rebuilds untouched flashcard / matching activities from the teacher's approved knowledge cards.</summary>
    [HttpPost("learning-paths/{learningPathId:guid}/refresh-cards")]
    [HttpPost("learning-path-templates/{templateId:guid}/refresh-cards")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(KnowledgeCardRefreshResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<KnowledgeCardRefreshResultDto>> RefreshCards(Guid learningPathId, CancellationToken cancellationToken, Guid? templateId = null) =>
        Ok(await InScope(templateId, () => learningPathService.RefreshCardsAsync(learningPathId, cancellationToken), cancellationToken));

    /// <summary>
    /// Publishes a draft. Missing content is filled first (knowledge cards → bank → AI, best effort); activities still
    /// empty are dropped; what went out short is listed in <c>warnings</c>. Can take minutes when AI runs.
    /// <c>?topUp=false</c>: publish with the current questions only (no bank / AI top-up).
    /// </summary>
    [HttpPost("learning-paths/{learningPathId:guid}/publish")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathPublishResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathPublishResultDto>> Publish(
        Guid learningPathId, [FromQuery] bool topUp = true, CancellationToken cancellationToken = default) =>
        Ok(await learningPathService.PublishAsync(learningPathId, topUp, cancellationToken));

    [HttpPost("learning-paths/{learningPathId:guid}/archive")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathDetailDto>> Archive(Guid learningPathId, CancellationToken cancellationToken) =>
        Ok(await learningPathService.ArchiveAsync(learningPathId, cancellationToken));

    /// <summary>Changes the title of a path (any status).</summary>
    [HttpPatch("learning-paths/{learningPathId:guid}")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathDetailDto>> Rename(
        Guid learningPathId, [FromBody] SaveLearningPathTemplateRequest request, CancellationToken cancellationToken) =>
        Ok(await learningPathService.RenameAsync(learningPathId, request.Name, cancellationToken));

    /// <summary>Brings a hidden path back for the student.</summary>
    [HttpPost("learning-paths/{learningPathId:guid}/unarchive")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathDetailDto>> Unarchive(Guid learningPathId, CancellationToken cancellationToken) =>
        Ok(await learningPathService.UnarchiveAsync(learningPathId, cancellationToken));

    [HttpDelete("learning-paths/{learningPathId:guid}")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid learningPathId, CancellationToken cancellationToken)
    {
        await learningPathService.DeleteAsync(learningPathId, cancellationToken);
        return NoContent();
    }

    // ── Teacher or student ──────────────────────────────────────────────────

    // ── Templates ("Kho lộ trình mẫu") ──────────────────────────────────────

    /// <summary>Saves a path (any status) to the teacher's library: content only, no student, dates or progress.</summary>
    [HttpPost("learning-paths/{learningPathId:guid}/template")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathTemplateDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<LearningPathTemplateDto>> SaveAsTemplate(
        Guid learningPathId, [FromBody] SaveLearningPathTemplateRequest request, CancellationToken cancellationToken)
    {
        var result = await learningPathService.SaveAsTemplateAsync(
            learningPathId, new SaveLearningPathTemplateInput(request.Name, request.Description), cancellationToken);
        return Created($"api/learning-path-templates/{result.TemplateId}", result);
    }

    [HttpGet("learning-path-templates")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(IReadOnlyList<LearningPathTemplateDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LearningPathTemplateDto>>> ListTemplates(
        [FromQuery] Guid? subjectId, [FromQuery] Guid? classId, CancellationToken cancellationToken) =>
        Ok(await learningPathService.ListTemplatesAsync(subjectId, classId, cancellationToken));

    [HttpGet("learning-path-templates/{templateId:guid}")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathDetailDto>> GetTemplateDetail(Guid templateId, CancellationToken cancellationToken) =>
        Ok(await learningPathService.GetTemplateDetailAsync(templateId, cancellationToken));

    [HttpPatch("learning-path-templates/{templateId:guid}")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathTemplateDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathTemplateDto>> RenameTemplate(
        Guid templateId, [FromBody] SaveLearningPathTemplateRequest request, CancellationToken cancellationToken) =>
        Ok(await learningPathService.RenameTemplateAsync(
            templateId, new SaveLearningPathTemplateInput(request.Name, request.Description), cancellationToken));

    [HttpDelete("learning-path-templates/{templateId:guid}")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteTemplate(Guid templateId, CancellationToken cancellationToken)
    {
        await learningPathService.DeleteTemplateAsync(templateId, cancellationToken);
        return NoContent();
    }

    /// <summary>Gives a template to a student: creates a new DRAFT path with the template's content.</summary>
    [HttpPost("learning-path-templates/{templateId:guid}/classes/{classId:guid}/students/{studentId:guid}/learning-paths")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<LearningPathDetailDto>> ApplyTemplate(
        Guid templateId,
        Guid classId,
        Guid studentId,
        [FromBody] ApplyLearningPathTemplateRequest request,
        CancellationToken cancellationToken)
    {
        var result = await learningPathService.ApplyTemplateAsync(
            templateId, classId, studentId,
            new ApplyLearningPathTemplateInput(request.StartDate, request.Weekdays, request.Title),
            cancellationToken);
        return CreatedAtAction(nameof(GetForTeacher), new { learningPathId = result.Summary.LearningPathId }, result);
    }

    [HttpGet("learning-paths/{learningPathId:guid}/report")]
    [ProducesResponseType(typeof(LearningPathReportDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathReportDto>> GetReport(Guid learningPathId, CancellationToken cancellationToken) =>
        Ok(await learningPathService.GetReportAsync(learningPathId, cancellationToken));

    // ── Student ─────────────────────────────────────────────────────────────

    [HttpGet("student/learning-paths")]
    [Authorize(Roles = RoleNames.Student)]
    [ProducesResponseType(typeof(IReadOnlyList<LearningPathSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LearningPathSummaryDto>>> ListMine(CancellationToken cancellationToken) =>
        Ok(await learningPathService.ListMineAsync(cancellationToken));

    [HttpGet("student/learning-paths/{learningPathId:guid}")]
    [Authorize(Roles = RoleNames.Student)]
    [ProducesResponseType(typeof(LearningPathDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<LearningPathDetailDto>> GetMine(Guid learningPathId, CancellationToken cancellationToken) =>
        Ok(await learningPathService.GetMineAsync(learningPathId, cancellationToken));

    [HttpGet("student/learning-paths/{learningPathId:guid}/flashcards/due")]
    [Authorize(Roles = RoleNames.Student)]
    [ProducesResponseType(typeof(FlashcardReviewQueueDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<FlashcardReviewQueueDto>> GetDueFlashcards(Guid learningPathId, CancellationToken cancellationToken) =>
        Ok(await learningPathService.GetDueFlashcardsAsync(learningPathId, cancellationToken));

    [HttpPost("student/learning-paths/{learningPathId:guid}/flashcards/review")]
    [Authorize(Roles = RoleNames.Student)]
    [ProducesResponseType(typeof(FlashcardReviewResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<FlashcardReviewResultDto>> ReviewFlashcard(
        Guid learningPathId, [FromBody] ReviewFlashcardRequest request, CancellationToken cancellationToken) =>
        Ok(await learningPathService.ReviewFlashcardAsync(learningPathId, request.CardId, request.Remembered, cancellationToken));

    /// <summary>Instant feedback for answered items of a QUIZ / MATCHING activity (games). Records nothing.</summary>
    [HttpPost("student/learning-paths/activities/{activityId:guid}/check")]
    [Authorize(Roles = RoleNames.Student)]
    [ProducesResponseType(typeof(IReadOnlyList<CheckedItem>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CheckedItem>>> CheckActivity(
        Guid activityId,
        [FromBody] SubmitActivityRequest request,
        CancellationToken cancellationToken) =>
        Ok(await learningPathService.CheckActivityAsync(
            activityId,
            new ActivitySubmission(
                request.Answers?.Select(a => new QuizAnswerSubmission(a.QuestionId, a.SelectedOptionIds, a.Statements)).ToList(),
                request.Matches?.Select(m => new MatchSubmission(m.LeftId, m.RightId)).ToList(),
                null),
            cancellationToken));

    [HttpPost("student/learning-paths/activities/{activityId:guid}/submit")]
    [Authorize(Roles = RoleNames.Student)]
    [ProducesResponseType(typeof(SubmitActivityResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<SubmitActivityResultDto>> SubmitActivity(
        Guid activityId,
        [FromBody] SubmitActivityRequest request,
        CancellationToken cancellationToken) =>
        Ok(await learningPathService.SubmitActivityAsync(
            activityId,
            new ActivitySubmission(
                request.Answers?.Select(a => new QuizAnswerSubmission(a.QuestionId, a.SelectedOptionIds, a.Statements)).ToList(),
                request.Matches?.Select(m => new MatchSubmission(m.LeftId, m.RightId)).ToList(),
                request.KnownCardIds),
            cancellationToken));
}
