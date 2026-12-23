using FluentValidation;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Application.Services.Assignments.Models;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    private const int MaxAiEditPromptLength = 2000;

    public async Task<ExamImportQuestionAiEditAcceptedDto> RequestQuestionAiEditAsync(
        Guid jobId,
        Guid questionId,
        RequestExamImportQuestionAiEditInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (requestExamImportQuestionAiEditInputValidator ?? new RequestExamImportQuestionAiEditValidator()).ValidateAndThrowAppAsync(input, cancellationToken);

        var prompt = input.Prompt?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(prompt))
        {
            throw new BadRequestException("Hãy mô tả cách bạn muốn chỉnh câu hỏi.", "EMPTY_AI_EDIT_PROMPT");
        }

        if (prompt.Length > MaxAiEditPromptLength)
        {
            throw new BadRequestException("Mô tả chỉnh sửa quá dài.", "AI_EDIT_PROMPT_TOO_LONG");
        }

        if (string.IsNullOrWhiteSpace(input.Content))
        {
            throw new BadRequestException("Nội dung câu hỏi không được để trống.", "EMPTY_QUESTION_CONTENT");
        }

        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);

        var job = await examImportJobRepository.GetByIdAsync(jobId, asNoTracking: false, cancellationToken);
        if (job is null || job.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy tiến trình nhập đề thi.");
        }

        if (job.TeacherId != teacher.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền chỉnh sửa đề thi này.");
        }

        if (job.Status != ExamImportStatus.ReviewRequired)
        {
            throw new BadRequestException(
                "Chỉ có thể nhờ AI chỉnh câu hỏi khi đề thi ở trạng thái chờ duyệt (ReviewRequired).",
                "INVALID_JOB_STATUS");
        }

        var parsedResult = await ExamImportResultLoader.LoadAndParseResultAsync(
            job, objectStorageService, storageOptions.Value.BucketName, logger, cancellationToken);
        var existingCorrections = await examImportJobRepository.GetCorrectionsByJobIdAsync(jobId, cancellationToken);
        var mergedQuestions = ExamImportResultLoader.MergeQuestionsWithCorrections(
            jobId,
            parsedResult.Questions ?? [],
            existingCorrections,
            logger,
            blocks: parsedResult.Blocks);
        var originalQuestion = mergedQuestions.FirstOrDefault(question => question.QuestionId == questionId)
            ?? throw new NotFoundException("Câu hỏi không thuộc kết quả nhập đề thi này.");

        var explanation = string.IsNullOrWhiteSpace(input.Explanation)
            ? originalQuestion.Explanation
            : input.Explanation;
        var imageKeys = ExamImportQuestionImageCollector.CollectObjectKeys(
            jobId,
            originalQuestion.ImageKey,
            input.Content,
            (input.Choices ?? []).Select(choice => choice.Content).Append(explanation));

        var editId = Guid.NewGuid();
        await using var creditHold = await HoldAiCreditsAsync(
            teacher.TeacherId, TuteClass.Application.Services.AiCredits.AiFeatures.QuestionEdit, 0, editId, cancellationToken);

        var edit = new ExamImportQuestionAiEdit
        {
            EditId = editId,
            JobId = jobId,
            QuestionId = questionId,
            Prompt = prompt,
            Status = ExamImportQuestionAiEditStatuses.Queued,
        };

        var command = QuestionEditCommandMapper.ToAiCommand(
            job,
            edit,
            originalQuestion,
            input with { Prompt = prompt },
            imageKeys,
            edit.EditId,
            DateTime.UtcNow,
            await FigureContextAsync(jobId, questionId, input.Figure, cancellationToken));
        edit.RequestJson = QuestionEditAiContract.Serialize(command);

        var outboxMessage = new OutboxMessage
        {
            Id = edit.EditId,
            EventType = QuestionEditAiContract.EventType,
            AggregateId = job.JobId.ToString(),
            Payload = edit.RequestJson,
            Status = OutboxMessageStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        await examImportJobRepository.AddQuestionAiEditAsync(edit, cancellationToken);
        await outboxRepository.AddAsync(outboxMessage, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        creditHold.Keep();

        logger.LogInformation(
            "Queued question AI edit EditId={EditId} JobId={JobId} QuestionId={QuestionId} ImageKeyCount={ImageKeyCount}",
            edit.EditId, jobId, questionId, imageKeys.Count);

        return new ExamImportQuestionAiEditAcceptedDto(edit.EditId, edit.Status);
    }

    public async Task<ExamImportQuestionAiEditDto> GetQuestionAiEditAsync(
        Guid jobId,
        Guid editId,
        CancellationToken cancellationToken = default)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);

        var job = await examImportJobRepository.GetByIdAsync(jobId, asNoTracking: true, cancellationToken);
        if (job is null || job.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy tiến trình nhập đề thi.");
        }

        if (job.TeacherId != teacher.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền xem dữ liệu duyệt của đề thi này.");
        }

        var edit = await examImportJobRepository.GetQuestionAiEditAsync(jobId, editId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy yêu cầu chỉnh câu bằng AI.");

        var dto = MapAiEdit(edit);
        var previewKey = StoredPreviewKey(edit);
        if (previewKey is null || dto.FigureAction != QuestionEditFigureActions.Redraw)
            return dto;
        var url = await objectStorageService.GetPresignedUrlAsync(
            storageOptions.Value.BucketName, previewKey, TimeSpan.FromMinutes(30), cancellationToken);
        return dto with { FigurePreviewUrl = url };
    }

    private static string? StoredPreviewKey(ExamImportQuestionAiEdit edit)
    {
        if (edit.Status != ExamImportQuestionAiEditStatuses.Completed || string.IsNullOrWhiteSpace(edit.ResultJson))
            return null;
        var stored = JsonSerializer.Deserialize<QuestionEditStoredResult>(edit.ResultJson, QuestionEditAiContract.JsonOptions);
        var key = stored?.FigurePreviewKey;
        // Only keys the AI service writes for this edit are signed.
        return key is not null && key.StartsWith($"question-edits/{edit.JobId}/{edit.EditId}/", StringComparison.Ordinal)
            ? key
            : null;
    }

    // A follow-up prompt on an unapplied proposal edits that proposal, figure included; otherwise the saved figure.
    private async Task<QuestionFigureContext?> FigureContextAsync(
        Guid jobId, Guid questionId, QuestionFigureInput? proposed, CancellationToken cancellationToken)
    {
        var current = stemVisualService is null
            ? null
            : await stemVisualService.GetFigureContextAsync(jobId, questionId, cancellationToken);
        if (proposed is null)
            return current;
        var source = string.IsNullOrWhiteSpace(proposed.FigureSource) ? null : proposed.FigureSource.Trim();
        var role = source is not null && source != current?.FigureSource ? "scaffold" : current?.VisualRole;
        return new QuestionFigureContext(source ?? (proposed.HasFigure ? current?.FigureSource : null), role, proposed.HasFigure);
    }

    internal static ExamImportQuestionAiEditDto MapAiEdit(ExamImportQuestionAiEdit edit)
    {
        ExamImportReviewQuestionDto? proposed = null;
        string? warning = null;
        var needsVisual = false;
        string? figureSource = null;
        var figureAction = QuestionEditFigureActions.None;
        if (edit.Status == ExamImportQuestionAiEditStatuses.Completed &&
            !string.IsNullOrWhiteSpace(edit.ResultJson))
        {
            var stored = JsonSerializer.Deserialize<QuestionEditStoredResult>(
                edit.ResultJson,
                QuestionEditAiContract.JsonOptions);
            if (stored is not null)
            {
                warning = string.IsNullOrWhiteSpace(stored.Warning) ? null : stored.Warning;
                needsVisual = stored.NeedsVisual;
                figureSource = stored.NeedsVisual && !string.IsNullOrWhiteSpace(stored.FigureSource) ? stored.FigureSource : null;
                figureAction = QuestionEditFigureActions.Normalize(stored.FigureAction, stored.NeedsVisual);
                proposed = new ExamImportReviewQuestionDto(
                    QuestionId: edit.QuestionId,
                    OrderIndex: stored.OrderIndex,
                    QuestionType: stored.QuestionType,
                    Content: stored.Content,
                    Score: stored.Score,
                    Explanation: stored.Explanation,
                    Choices: stored.Choices,
                    ReviewIssues: []);
            }
        }

        return new ExamImportQuestionAiEditDto(
            EditId: edit.EditId,
            JobId: edit.JobId,
            QuestionId: edit.QuestionId,
            Status: edit.Status,
            Warning: warning,
            ErrorMessage: edit.Status == ExamImportQuestionAiEditStatuses.Failed ? edit.ErrorMessage : null,
            ProposedQuestion: proposed,
            NeedsVisual: needsVisual,
            FigureSource: figureSource,
            FigureAction: figureAction);
    }
}
