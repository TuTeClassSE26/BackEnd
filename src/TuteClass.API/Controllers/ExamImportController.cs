using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.ExamImports;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.ExamImports;
using TuteClass.Application.Services.ExamImports.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

[Authorize(Roles = RoleNames.Teacher)]
[ApiController]
[Route("api/exam-imports")]
public sealed class ExamImportController(
    IExamImportService examImportService,
    IExamImportReviewService examImportReviewService,
    IExamPublishService examPublishService) : ControllerBase
{
    [HttpPost]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(ExamImportUploadResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ExamImportUploadResponse>> UploadExamImport(
        [FromForm] ExamImportUploadRequest request,
        CancellationToken cancellationToken)
    {
        if (request.File is null || request.File.Length == 0)
        {
            throw new BadRequestException("Tệp đề thi không được để trống.", "EMPTY_EXAM_FILE");
        }

        await using var stream = request.File.OpenReadStream();
        var input = new UploadExamImportInput(
            stream,
            request.File.FileName,
            request.File.ContentType,
            request.File.Length,
            request.ExamName,
            request.SubjectId,
            request.GradeId,
            request.SessionId);

        var result = await examImportService.UploadExamImportAsync(input, cancellationToken);

        return Ok(new ExamImportUploadResponse(
            result.JobId,
            result.ExamName,
            result.SubjectId,
            result.GradeId,
            result.SessionId,
            result.FileName,
            result.FileSizeBytes,
            result.ContentType,
            result.Status,
            result.Progress,
            result.OriginalBucket,
            result.OriginalKey,
            result.Message));
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ExamImportDraftListItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ExamImportDraftListItemResponse>>> GetDraftsByClass(
        [FromQuery] Guid classId,
        CancellationToken cancellationToken)
    {
        var drafts = await examImportService.GetDraftsByClassAsync(classId, cancellationToken);

        return Ok(drafts.Select(draft => new ExamImportDraftListItemResponse(
            JobId: draft.JobId,
            ClassId: draft.ClassId,
            SessionId: draft.SessionId,
            ExamName: draft.ExamName,
            Status: draft.Status,
            CreatedAt: draft.CreatedAt,
            Session: draft.Session is null
                ? null
                : new ExamImportDraftSessionResponse(
                    SessionId: draft.Session.SessionId,
                    StartDateTime: draft.Session.StartDateTime,
                    EndDateTime: draft.Session.EndDateTime,
                    Status: draft.Session.Status,
                    Lesson: draft.Session.Lesson is null
                        ? null
                        : new ExamImportDraftSessionLessonResponse(
                            LessonId: draft.Session.Lesson.LessonId,
                            LessonNumber: draft.Session.Lesson.LessonNumber,
                            Title: draft.Session.Lesson.Title)))).ToList());
    }

    [HttpGet("{jobId:guid}")]
    [ProducesResponseType(typeof(ExamImportJobStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamImportJobStatusResponse>> GetJobStatus(
        [FromRoute] Guid jobId,
        CancellationToken cancellationToken)
    {
        var result = await examImportService.GetJobStatusAsync(jobId, cancellationToken);

        ExamImportJobErrorResponse? errorResponse = null;
        if (result.Error is not null)
        {
            errorResponse = new ExamImportJobErrorResponse(result.Error.Code, result.Error.Message);
        }

        return Ok(new ExamImportJobStatusResponse(
            JobId: result.JobId,
            Status: result.Status,
            Progress: result.Progress,
            CurrentStage: result.CurrentStage,
            PreviewAvailable: result.PreviewAvailable,
            CompletedAt: result.CompletedAt,
            Error: errorResponse));
    }

    [HttpGet("{jobId:guid}/review")]
    [ProducesResponseType(typeof(ExamImportReviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamImportReviewResponse>> GetReview(
        [FromRoute] Guid jobId,
        CancellationToken cancellationToken)
    {
        var review = await examImportReviewService.GetReviewAsync(jobId, cancellationToken);

        var questions = review.Questions.Select(q => new ExamImportReviewQuestionResponse(
            QuestionId: q.QuestionId,
            OrderIndex: q.OrderIndex,
            QuestionType: q.QuestionType,
            Content: q.Content,
            Score: q.Score,
            Explanation: q.Explanation,
            Choices: q.Choices.Select(c => new ExamImportReviewChoiceResponse(
                OptionId: c.OptionId,
                Content: c.Content,
                IsCorrect: c.IsCorrect,
                OrderIndex: c.OrderIndex,
                Label: c.Label)).ToList(),
            ReviewIssues: q.ReviewIssues.Select(i => new ExamImportReviewIssueResponse(
                Code: i.Code,
                Message: i.Message,
                Severity: i.Severity,
                Field: i.Field)).ToList(),
            Sequence: q.Sequence,
            ContentFormat: q.ContentFormat,
            ImageKey: q.ImageKey,
            ImageUrl: q.ImageUrl,
            SourceBlockIds: q.SourceBlockIds)).ToList();

        var globalIssues = review.ReviewIssues.Select(i => new ExamImportReviewIssueResponse(
            Code: i.Code,
            Message: i.Message,
            Severity: i.Severity,
            Field: i.Field)).ToList();

        return Ok(new ExamImportReviewResponse(
            JobId: review.JobId,
            Status: review.Status,
            ExamName: review.ExamName,
            SubjectId: review.SubjectId,
            GradeId: review.GradeId,
            SessionId: review.SessionId,
            PreviewUrl: review.PreviewUrl,
            PreviewReference: review.PreviewReference,
            Questions: questions,
            ReviewIssues: globalIssues,
            DurationMinutes: review.DurationMinutes));
    }

    [HttpPatch("{jobId:guid}/questions/{questionId:guid}")]
    [ProducesResponseType(typeof(ExamImportReviewQuestionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExamImportReviewQuestionResponse>> UpdateQuestion(
        [FromRoute] Guid jobId,
        [FromRoute] Guid questionId,
        [FromBody] UpdateExamImportQuestionRequest request,
        CancellationToken cancellationToken)
    {
        var input = new UpdateExamImportQuestionInput(
            Content: request.Content,
            QuestionType: request.QuestionType,
            Score: request.Score,
            OrderIndex: request.OrderIndex,
            Explanation: request.Explanation,
            Choices: (request.Choices ?? []).Select(c => new UpdateExamImportChoiceInput(
                OptionId: c.OptionId,
                Content: c.Content,
                IsCorrect: c.IsCorrect,
                OrderIndex: c.OrderIndex,
                Label: c.Label)).ToList());

        var updated = await examImportReviewService.UpdateQuestionAsync(jobId, questionId, input, cancellationToken);

        return Ok(new ExamImportReviewQuestionResponse(
            QuestionId: updated.QuestionId,
            OrderIndex: updated.OrderIndex,
            QuestionType: updated.QuestionType,
            Content: updated.Content,
            Score: updated.Score,
            Explanation: updated.Explanation,
            Choices: updated.Choices.Select(c => new ExamImportReviewChoiceResponse(
                OptionId: c.OptionId,
                Content: c.Content,
                IsCorrect: c.IsCorrect,
                OrderIndex: c.OrderIndex,
                Label: c.Label)).ToList(),
            ReviewIssues: updated.ReviewIssues.Select(i => new ExamImportReviewIssueResponse(
                Code: i.Code,
                Message: i.Message,
                Severity: i.Severity,
                Field: i.Field)).ToList(),
            Sequence: updated.Sequence,
            ContentFormat: updated.ContentFormat,
            ImageKey: updated.ImageKey,
            ImageUrl: updated.ImageUrl,
            SourceBlockIds: updated.SourceBlockIds));
    }

    [HttpPut("{jobId:guid}/question-scores")]
    [ProducesResponseType(typeof(ExamImportQuestionScoresResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExamImportQuestionScoresResponse>> UpdateQuestionScores(
        [FromRoute] Guid jobId,
        [FromBody] UpdateExamImportQuestionScoresRequest request,
        CancellationToken cancellationToken)
    {
        var input = new UpdateExamImportQuestionScoresInput(
            Questions: (request.Questions ?? []).Select(item =>
                new UpdateExamImportQuestionScoreItemInput(item.QuestionId, item.Score)).ToList());

        var result = await examImportReviewService.UpdateQuestionScoresAsync(jobId, input, cancellationToken);

        return Ok(new ExamImportQuestionScoresResponse(
            JobId: result.JobId,
            TotalScore: result.TotalScore,
            Questions: result.Questions
                .Select(item => new ExamImportQuestionScoreItemResponse(item.QuestionId, item.Score))
                .ToList()));
    }

    [HttpPost("{jobId:guid}/verify")]
    [ProducesResponseType(typeof(ExamImportJobStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExamImportJobStatusResponse>> VerifyImport(
        [FromRoute] Guid jobId,
        CancellationToken cancellationToken)
    {
        var result = await examImportReviewService.VerifyImportAsync(jobId, cancellationToken);

        return Ok(new ExamImportJobStatusResponse(
            JobId: result.JobId,
            Status: result.Status,
            Progress: result.Progress,
            CurrentStage: result.CurrentStage,
            PreviewAvailable: result.PreviewAvailable,
            CompletedAt: result.CompletedAt,
            Error: null));
    }

    [HttpPost("{jobId:guid}/reopen-review")]
    [ProducesResponseType(typeof(ExamImportJobStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExamImportJobStatusResponse>> ReopenReview(
        [FromRoute] Guid jobId,
        CancellationToken cancellationToken)
    {
        var result = await examImportReviewService.ReopenReviewAsync(jobId, cancellationToken);

        return Ok(new ExamImportJobStatusResponse(
            JobId: result.JobId,
            Status: result.Status,
            Progress: result.Progress,
            CurrentStage: result.CurrentStage,
            PreviewAvailable: result.PreviewAvailable,
            CompletedAt: result.CompletedAt,
            Error: null));
    }

    [HttpPost("{jobId:guid}/publish")]
    [ProducesResponseType(typeof(PublishedExamResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PublishedExamResponse>> PublishExam(
        [FromRoute] Guid jobId,
        [FromBody] PublishExamRequest request,
        CancellationToken cancellationToken)
    {
        var input = new PublishExamInput(
            SessionId: request.SessionId,
            Deadline: request.Deadline,
            DurationMinutes: request.DurationMinutes);

        var result = await examPublishService.PublishExamAsync(jobId, input, cancellationToken);

        return Ok(new PublishedExamResponse(
            JobId: result.JobId,
            ExamId: result.ExamId,
            ExamName: result.ExamName,
            ClassId: result.ClassId,
            SessionId: result.SessionId,
            Deadline: result.Deadline,
            DurationMinutes: result.DurationMinutes,
            QuestionCount: result.QuestionCount,
            TotalScore: result.TotalScore,
            Status: result.Status,
            PublishedAt: result.PublishedAt));
    }
}
