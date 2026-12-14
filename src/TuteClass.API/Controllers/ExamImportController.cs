using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.Assignments;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

[Authorize(Roles = RoleNames.Teacher)]
[ApiController]
[Route("api/exam-imports")]
public sealed class ExamImportController(IAssignmentService assignmentService) : ControllerBase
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
            request.SessionId,
            request.TextbookSeriesId);

        var result = await assignmentService.UploadExamImportAsync(input, cancellationToken);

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

    [HttpPost("ai-generate")]
    [ProducesResponseType(typeof(ExamImportAiGenerateResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ExamImportAiGenerateResponse>> StartAiGenerate(
        [FromBody] ExamImportAiGenerateRequest request,
        CancellationToken cancellationToken)
    {
        var input = new StartAssignmentAiGenerateInput(
            request.ExamName,
            request.SubjectId,
            request.GradeId,
            request.SessionId,
            request.TextbookSeriesId,
            (request.Matrix ?? []).Select(row => new AssignmentMatrixRow(
                row.KnowledgeNodeId,
                row.Recognize,
                row.Understand,
                row.Apply,
                row.Mcq,
                row.TrueFalse,
                row.Essay,
                row.RequirementText,
                row.ApplyHigh)).ToList(),
            request.TotalScore);

        var result = await assignmentService.StartAssignmentAiGenerateAsync(input, cancellationToken);

        return Ok(new ExamImportAiGenerateResponse(
            result.JobId,
            result.ExamName,
            result.SubjectId,
            result.GradeId,
            result.SessionId,
            result.Status,
            result.Progress,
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
        var drafts = await assignmentService.GetDraftsByClassAsync(classId, cancellationToken);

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
        var result = await assignmentService.GetJobStatusAsync(jobId, cancellationToken);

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
            Error: errorResponse,
            ClassId: result.ClassId));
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
        var review = await assignmentService.GetReviewAsync(jobId, cancellationToken);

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
            SourceBlockIds: q.SourceBlockIds,
            PageNumber: q.PageNumber,
            Rubric: q.Rubric, QuestionVersion: q.QuestionVersion, QuestionSnapshotHash: q.QuestionSnapshotHash, Visual: q.Visual,
            CurriculumNodeId: q.CurriculumNodeId,
            ChapterNodeId: q.ChapterNodeId,
            ChapterName: q.ChapterName,
            LessonNodeId: q.LessonNodeId,
            LessonName: q.LessonName,
            KnowledgeName: q.KnowledgeName,
            CognitiveLevel: q.CognitiveLevel,
            TagSource: q.TagSource,
            TagConfidence: q.TagConfidence,
            TagConfirmed: q.TagConfirmed,
            ContentRevision: q.ContentRevision)).ToList();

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
            DurationMinutes: review.DurationMinutes,
            FigureUrls: review.FigureUrls, ReviewVersion: review.ReviewVersion,
            TextbookSeriesId: review.TextbookSeriesId));
    }

    [HttpPost("{jobId:guid}/figures")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6_000_000)]
    [ProducesResponseType(typeof(ExamImportFigureUploadResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamImportFigureUploadResponse>> UploadFigure(
        [FromRoute] Guid jobId,
        [FromForm] ExamImportFigureUploadRequest request,
        CancellationToken cancellationToken)
    {
        if (request.File is null || request.File.Length == 0)
        {
            throw new BadRequestException("Tệp đính kèm không được để trống.", "EMPTY_FIGURE_FILE");
        }

        await using var stream = request.File.OpenReadStream();
        var result = await assignmentService.UploadExamImportFigureAsync(
            jobId,
            new ExamImportFigureUploadInput(
                stream,
                request.File.FileName,
                request.File.ContentType,
                request.File.Length),
            cancellationToken);

        return Ok(new ExamImportFigureUploadResponse(result.Filename, result.ImageUrl));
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
                Label: c.Label)).ToList(),
            Rubric: request.Rubric,
            ExpectedQuestionVersion: request.ExpectedQuestionVersion,
            ExpectedSnapshotHash: request.ExpectedSnapshotHash,
            UpdateTags: request.UpdateTags,
            CurriculumNodeId: request.CurriculumNodeId,
            CognitiveLevel: request.CognitiveLevel,
            TagConfirmed: request.TagConfirmed,
            ExpectedContentRevision: request.ExpectedContentRevision,
            DropFigure: request.DropFigure,
            FigureSource: request.FigureSource);

        var updated = await assignmentService.UpdateQuestionAsync(jobId, questionId, input, cancellationToken);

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
            SourceBlockIds: updated.SourceBlockIds,
            PageNumber: updated.PageNumber,
            Rubric: updated.Rubric, QuestionVersion: updated.QuestionVersion, QuestionSnapshotHash: updated.QuestionSnapshotHash, Visual: updated.Visual,
            CurriculumNodeId: updated.CurriculumNodeId,
            ChapterNodeId: updated.ChapterNodeId,
            ChapterName: updated.ChapterName,
            LessonNodeId: updated.LessonNodeId,
            LessonName: updated.LessonName,
            KnowledgeName: updated.KnowledgeName,
            CognitiveLevel: updated.CognitiveLevel,
            TagSource: updated.TagSource,
            TagConfidence: updated.TagConfidence,
            TagConfirmed: updated.TagConfirmed,
            ContentRevision: updated.ContentRevision));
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

        var result = await assignmentService.UpdateQuestionScoresAsync(jobId, input, cancellationToken);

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
        var result = await assignmentService.VerifyImportAsync(jobId, cancellationToken);

        return Ok(new ExamImportJobStatusResponse(
            JobId: result.JobId,
            Status: result.Status,
            Progress: result.Progress,
            CurrentStage: result.CurrentStage,
            PreviewAvailable: result.PreviewAvailable,
            CompletedAt: result.CompletedAt,
            Error: null,
            ClassId: result.ClassId));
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
        var result = await assignmentService.ReopenReviewAsync(jobId, cancellationToken);

        return Ok(new ExamImportJobStatusResponse(
            JobId: result.JobId,
            Status: result.Status,
            Progress: result.Progress,
            CurrentStage: result.CurrentStage,
            PreviewAvailable: result.PreviewAvailable,
            CompletedAt: result.CompletedAt,
            Error: null,
            ClassId: result.ClassId));
    }

    [HttpPut("{jobId:guid}/draft")]
    [ProducesResponseType(typeof(ExamImportSaveDraftResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamImportSaveDraftResponse>> SaveDraft(
        [FromRoute] Guid jobId,
        CancellationToken cancellationToken)
    {
        var result = await assignmentService.SaveExamImportDraftAsync(jobId, cancellationToken);
        return Ok(new ExamImportSaveDraftResponse(
            JobId: result.JobId,
            AssignmentId: result.AssignmentId,
            Status: result.Status,
            SavedAt: result.SavedAt,
            Questions: result.Questions.Select(q => new ExamImportSaveDraftQuestionResponse(
                SourceQuestionId: q.SourceQuestionId,
                QuestionId: q.QuestionId,
                OrderIndex: q.OrderIndex,
                ContentVersion: q.ContentVersion)).ToList()));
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
            DurationMinutes: request.DurationMinutes,
            ExamName: request.ExamName, ExpectedReviewVersion: request.ExpectedReviewVersion, ExpectedQuestions: request.ExpectedQuestions?.Select(binding => binding.ToInput()).ToList());

        var result = await assignmentService.PublishExamAsync(jobId, input, cancellationToken);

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

    [HttpPost("{jobId:guid}/questions/{questionId:guid}/ai-edits")]
    [ProducesResponseType(typeof(ExamImportQuestionAiEditAcceptedResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExamImportQuestionAiEditAcceptedResponse>> RequestQuestionAiEdit(
        [FromRoute] Guid jobId,
        [FromRoute] Guid questionId,
        [FromBody] RequestExamImportQuestionAiEditRequest request,
        CancellationToken cancellationToken)
    {
        var input = new RequestExamImportQuestionAiEditInput(
            Prompt: request.Prompt,
            Content: request.Content,
            QuestionType: request.QuestionType,
            Explanation: request.Explanation,
            Choices: (request.Choices ?? []).Select(c => new UpdateExamImportChoiceInput(
                OptionId: c.OptionId,
                Content: c.Content,
                IsCorrect: c.IsCorrect,
                OrderIndex: c.OrderIndex,
                Label: c.Label)).ToList(),
            Figure: request.Figure is null ? null : new QuestionFigureInput(request.Figure.FigureSource, request.Figure.HasFigure),
            ChapterName: request.ChapterName,
            LessonName: request.LessonName,
            CognitiveLevel: request.CognitiveLevel,
            KnowledgeName: request.KnowledgeName);

        var result = await assignmentService.RequestQuestionAiEditAsync(jobId, questionId, input, cancellationToken);
        return Accepted(
            $"/api/exam-imports/{jobId}/ai-edits/{result.EditId}",
            new ExamImportQuestionAiEditAcceptedResponse(result.EditId, result.Status));
    }

    [HttpGet("{jobId:guid}/ai-edits/{editId:guid}")]
    [ProducesResponseType(typeof(ExamImportQuestionAiEditResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamImportQuestionAiEditResponse>> GetQuestionAiEdit(
        [FromRoute] Guid jobId,
        [FromRoute] Guid editId,
        CancellationToken cancellationToken)
    {
        var result = await assignmentService.GetQuestionAiEditAsync(jobId, editId, cancellationToken);
        return Ok(new ExamImportQuestionAiEditResponse(
            EditId: result.EditId,
            JobId: result.JobId,
            QuestionId: result.QuestionId,
            Status: result.Status,
            Warning: result.Warning,
            ErrorMessage: result.ErrorMessage,
            ProposedQuestion: result.ProposedQuestion is null
                ? null
                : ToQuestionResponse(result.ProposedQuestion),
            NeedsVisual: result.NeedsVisual,
            FigureSource: result.FigureSource,
            FigureAction: result.FigureAction,
            FigurePreviewUrl: result.FigurePreviewUrl));
    }

    private static ExamImportReviewQuestionResponse ToQuestionResponse(ExamImportReviewQuestionDto updated)
        => new(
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
            SourceBlockIds: updated.SourceBlockIds,
            PageNumber: updated.PageNumber,
            Rubric: updated.Rubric, QuestionVersion: updated.QuestionVersion, QuestionSnapshotHash: updated.QuestionSnapshotHash, Visual: updated.Visual,
            CurriculumNodeId: updated.CurriculumNodeId,
            ChapterNodeId: updated.ChapterNodeId,
            ChapterName: updated.ChapterName,
            LessonNodeId: updated.LessonNodeId,
            LessonName: updated.LessonName,
            KnowledgeName: updated.KnowledgeName,
            CognitiveLevel: updated.CognitiveLevel,
            TagSource: updated.TagSource,
            TagConfidence: updated.TagConfidence,
            TagConfirmed: updated.TagConfirmed);
}
