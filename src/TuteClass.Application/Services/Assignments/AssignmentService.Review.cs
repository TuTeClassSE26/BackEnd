using FluentValidation;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Application.Services.Assignments.Models;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<ExamImportReviewDto> GetReviewAsync(
        Guid jobId,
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
            logger.LogWarning(
                "Teacher {TeacherId} attempted to access review for job {JobId} owned by teacher {OwnerTeacherId}",
                teacher.TeacherId, jobId, job.TeacherId);
            throw new ForbiddenException("Bạn không có quyền xem dữ liệu duyệt của đề thi này.");
        }

        if (job.Status is ExamImportStatus.Queued or ExamImportStatus.Uploading or ExamImportStatus.Processing)
        {
            throw new BadRequestException(
                "Tiến trình nhập đề thi đang được xử lý, chưa sẵn sàng để duyệt.",
                "JOB_NOT_READY");
        }

        if (job.Status == ExamImportStatus.Failed)
        {
            throw new BadRequestException(
                "Tiến trình nhập đề thi đã thất bại và không thể duyệt.",
                "JOB_FAILED");
        }

        var parsedResult = await ExamImportResultLoader.LoadAndParseResultAsync(
            job, objectStorageService, storageOptions.Value.BucketName, logger, cancellationToken);

        var corrections = await examImportJobRepository.GetCorrectionsByJobIdAsync(jobId, cancellationToken);
        var mergedQuestions = ExamImportResultLoader.MergeQuestionsWithCorrections(
            jobId,
            parsedResult.Questions ?? [],
            corrections,
            logger,
            parsedResult.ReviewIssues,
            parsedResult.Blocks);

        var artifactBucket = job.ResultBucket ?? storageOptions.Value.BucketName;
        mergedQuestions = await ExamImportResultLoader.EnrichQuestionImageUrlsAsync(
            jobId,
            artifactBucket,
            objectStorageService,
            mergedQuestions,
            TimeSpan.FromMinutes(15),
            logger,
            cancellationToken);

        var figureUrls = await ExamImportResultLoader.PresignFigureUrlsAsync(
            jobId,
            artifactBucket,
            objectStorageService,
            mergedQuestions,
            TimeSpan.FromMinutes(15),
            logger,
            cancellationToken);

        string? previewUrl = null;
        if (!string.IsNullOrWhiteSpace(job.PreviewBucket) && !string.IsNullOrWhiteSpace(job.PreviewKey))
        {
            try
            {
                previewUrl = await objectStorageService.GetPresignedUrlAsync(
                    job.PreviewBucket,
                    job.PreviewKey,
                    TimeSpan.FromMinutes(15),
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not generate presigned preview URL for JobId={JobId}", jobId);
            }
        }

        var globalIssues = (parsedResult.ReviewIssues ?? [])
            .Select(ExamImportResultLoader.ToReviewIssueDto)
            .ToList();

        logger.LogInformation(
            "Review loaded for JobId={JobId}: QuestionCount={QuestionCount}, CorrectionCount={CorrectionCount}, IssueCount={IssueCount}",
            jobId, mergedQuestions.Count, corrections?.Count ?? 0, globalIssues.Count);

        if (stemVisualService is not null)
            mergedQuestions = (await stemVisualService.EnrichReviewAsync(jobId, mergedQuestions, cancellationToken)).ToList();
        mergedQuestions = await AttachTagNamesAsync(job, mergedQuestions, cancellationToken);

        if (!string.IsNullOrWhiteSpace(job.TaggingWarning))
        {
            globalIssues.Insert(0, new ExamImportReviewIssueDto(
                "taggingFailed",
                job.TaggingWarning,
                "warning",
                null));
        }

        return new ExamImportReviewDto(
            JobId: job.JobId,
            Status: job.Status.ToApiValue(),
            ExamName: job.ExamName,
            SubjectId: job.SubjectId,
            GradeId: job.GradeId,
            SessionId: job.SessionId,
            PreviewUrl: previewUrl,
            PreviewReference: job.PreviewKey,
            Questions: mergedQuestions.Select(ExamImportQuestionRevision.WithRevision).ToList(),
            ReviewIssues: globalIssues,
            DurationMinutes: parsedResult.DurationMinutes is > 0
                ? parsedResult.DurationMinutes
                : null,
            FigureUrls: figureUrls, ReviewVersion: job.ConcurrencyToken,
            TextbookSeriesId: job.TextbookSeriesId);
    }

    public async Task<ExamImportReviewQuestionDto> UpdateQuestionAsync(
        Guid jobId,
        Guid questionId,
        UpdateExamImportQuestionInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (updateExamImportQuestionInputValidator ?? new UpdateExamImportQuestionValidator()).ValidateAndThrowAppAsync(input, cancellationToken);

        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);

        var job = await examImportJobRepository.GetByIdAsync(jobId, asNoTracking: false, cancellationToken);
        if (job is null || job.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy tiến trình nhập đề thi.");
        }

        if (job.TeacherId != teacher.TeacherId)
        {
            logger.LogWarning(
                "Teacher {TeacherId} attempted to edit question {QuestionId} for job {JobId} owned by teacher {OwnerTeacherId}",
                teacher.TeacherId, questionId, jobId, job.TeacherId);
            throw new ForbiddenException("Bạn không có quyền chỉnh sửa đề thi này.");
        }

        if (job.Status != ExamImportStatus.ReviewRequired)
        {
            throw new BadRequestException(
                "Chỉ có thể chỉnh sửa câu hỏi khi đề thi ở trạng thái chờ duyệt (ReviewRequired).",
                "INVALID_JOB_STATUS");
        }

        if (string.IsNullOrWhiteSpace(input.Content))
        {
            throw new BadRequestException("Nội dung câu hỏi không được để trống.", "EMPTY_QUESTION_CONTENT");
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
        var originalQuestion = mergedQuestions.FirstOrDefault(question => question.QuestionId == questionId);
        if (originalQuestion is null)
        {
            throw new NotFoundException("Câu hỏi không thuộc kết quả nhập đề thi này.");
        }

        // Saving from an outdated copy (another tab/device, an AI batch result) must not silently overwrite a newer one.
        var currentRevision = ExamImportQuestionRevision.Of(originalQuestion);
        if (input.ExpectedContentRevision is not null
            && !string.Equals(input.ExpectedContentRevision, currentRevision, StringComparison.Ordinal))
        {
            throw new ConflictException(
                "Câu hỏi này vừa được cập nhật từ nơi khác (tab hoặc thiết bị khác). Hãy xem bản mới nhất trước khi lưu.",
                "QUESTION_REVISION_CONFLICT")
            { CurrentBindings = new { questionId, contentRevision = currentRevision } };
        }

        if (input.Score is { } requestedScore && requestedScore != originalQuestion.Score)
        {
            throw new BadRequestException(
                "Điểm câu hỏi phải được cập nhật qua API batch question-scores.",
                "SCORE_UPDATE_REQUIRES_BATCH");
        }

        var score = originalQuestion.Score;
        var orderIndex = input.OrderIndex ?? originalQuestion.OrderIndex;
        if (orderIndex <= 0)
        {
            throw new BadRequestException("Thứ tự câu hỏi không hợp lệ.", "INVALID_QUESTION_ORDER");
        }

        var patch = ExamImportQuestionPatchSanitizer.Sanitize(
            input.Content,
            input.QuestionType,
            input.Explanation,
            input.Choices,
            originalQuestion.QuestionType);
        var questionType = patch.QuestionType;
        var sanitizedChoices = patch.Choices;
        var explanation = patch.Explanation;
        // A correction without explanation falls back to the generated one when questions are merged, so a
        // solution the teacher (or an applied AI edit) emptied is stored as "" to stay empty.
        var storedExplanation = explanation ?? (originalQuestion.Explanation is null ? null : string.Empty);
        var choicesJson = JsonSerializer.Serialize(sanitizedChoices, JsonOptions);
        var tags = await ResolveEditedTagsAsync(job, input, originalQuestion, cancellationToken);

        var existingCorrection = await examImportJobRepository.GetCorrectionAsync(jobId, questionId, cancellationToken);
        var isNewCorrection = existingCorrection is null;

        if (isNewCorrection)
        {
            var correction = new ExamImportQuestionCorrection
            {
                CorrectionId = Guid.NewGuid(),
                JobId = jobId,
                QuestionId = questionId,
                Content = patch.Content,
                QuestionType = questionType,
                Score = score,
                OrderIndex = orderIndex,
                ChoicesJson = choicesJson,
                Explanation = storedExplanation,
                Rubric = input.Rubric ?? originalQuestion.Rubric,
                CurriculumNodeId = tags.NodeId,
                CognitiveLevel = tags.Level,
                TagSource = tags.Source,
                TagConfidence = tags.Confidence,
                TagConfirmed = tags.Confirmed,
            };
            await examImportJobRepository.AddCorrectionAsync(correction, cancellationToken);
        }
        else
        {
            existingCorrection!.Content = patch.Content;
            existingCorrection.QuestionType = questionType;
            existingCorrection.Score = score;
            existingCorrection.OrderIndex = orderIndex;
            existingCorrection.ChoicesJson = choicesJson;
            existingCorrection.Explanation = storedExplanation;
            if (!string.IsNullOrWhiteSpace(input.Rubric))
            {
                existingCorrection.Rubric = input.Rubric;
            }

            existingCorrection.CurriculumNodeId = tags.NodeId;
            existingCorrection.CognitiveLevel = tags.Level;
            existingCorrection.TagSource = tags.Source;
            existingCorrection.TagConfidence = tags.Confidence;
            existingCorrection.TagConfirmed = tags.Confirmed;

            examImportJobRepository.UpdateCorrection(existingCorrection);
        }

        // Serialize correction against verify/publish. The job token is updated in
        // the same SaveChanges transaction as the correction row.

        examImportJobRepository.Update(job);

        var materialChange = patch.Content != originalQuestion.Content || questionType != originalQuestion.QuestionType
            || storedExplanation != originalQuestion.Explanation
            || JsonSerializer.Serialize(sanitizedChoices, JsonOptions) != JsonSerializer.Serialize(originalQuestion.Choices, JsonOptions)
            || !string.IsNullOrWhiteSpace(input.Rubric) && input.Rubric != originalQuestion.Rubric
            || input.DropFigure || !string.IsNullOrWhiteSpace(input.FigureSource);
        if (stemVisualService is not null && materialChange)
        {
            // The editor re-sends every field on each autosave, and the teacher-facing explanation/content can
            // differ from the generated source (e.g. the sample answer is rebuilt from barem checkpoints).
            // Only fields the teacher actually changed may reach the visual invalidation, otherwise a plain
            // save (barem, score...) would stale the AI illustration and drop the verified solution method.
            var edit = System.Text.Json.JsonSerializer.SerializeToNode(input, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
            if (edit is System.Text.Json.Nodes.JsonObject editObject)
            {
                if (patch.Content == originalQuestion.Content) editObject.Remove("content");
                if (storedExplanation == originalQuestion.Explanation) editObject.Remove("explanation");
                if (JsonSerializer.Serialize(sanitizedChoices, JsonOptions) == JsonSerializer.Serialize(originalQuestion.Choices, JsonOptions))
                    editObject.Remove("choices");
                if (questionType == originalQuestion.QuestionType) editObject.Remove("questionType");
            }
            await stemVisualService.InvalidateEditAsync(jobId, questionId,
                System.Text.Json.JsonSerializer.SerializeToElement(edit, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)), cancellationToken);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (TransactionConflictException)
        {
            throw new ConflictException(
                "Đề thi vừa được hiệu chỉnh hoặc xác nhận. Vui lòng tải lại trước khi sửa.",
                "IMPORT_CORRECTION_CONFLICT");
        }

        logger.LogInformation(
            "Question correction {Action} for JobId={JobId}, QuestionId={QuestionId} by TeacherId={TeacherId}: Type={QuestionType}, Score={Score}, ChoiceCount={ChoiceCount}",
            isNewCorrection ? "created" : "updated",
            jobId, questionId, teacher.TeacherId,
            questionType, score, sanitizedChoices.Count);

        var updatedQuestion = new ExamImportReviewQuestionDto(
            QuestionId: questionId,
            OrderIndex: orderIndex,
            QuestionType: questionType,
            Content: patch.Content,
            Score: score,
            Explanation: explanation,
            Choices: sanitizedChoices,
            ReviewIssues: [],
            Sequence: originalQuestion.Sequence ?? orderIndex,
            ContentFormat: originalQuestion.ContentFormat,
            ImageKey: originalQuestion.ImageKey,
            ImageUrl: originalQuestion.ImageUrl,
            SourceBlockIds: originalQuestion.SourceBlockIds,
            PageNumber: originalQuestion.PageNumber, Rubric: input.Rubric ?? originalQuestion.Rubric,
            CurriculumNodeId: tags.NodeId,
            CognitiveLevel: tags.Level?.ToString(),
            TagSource: tags.Source?.ToString(),
            TagConfidence: tags.Confidence,
            TagConfirmed: tags.Confirmed);
        var taggedQuestion = (await AttachTagNamesAsync(job, [updatedQuestion], cancellationToken)).Single();
        var enrichedQuestion = stemVisualService is null ? taggedQuestion
            : (await stemVisualService.EnrichReviewAsync(jobId, [taggedQuestion], cancellationToken)).Single();

        // The revision is computed from the stored state (same merge the review uses), so the client can send it
        // back on its next save without false conflicts.
        var savedCorrections = await examImportJobRepository.GetCorrectionsByJobIdAsync(jobId, cancellationToken);
        var savedQuestion = ExamImportResultLoader.MergeQuestionsWithCorrections(
                jobId, parsedResult.Questions ?? [], savedCorrections, logger, blocks: parsedResult.Blocks)
            .FirstOrDefault(question => question.QuestionId == questionId);
        return savedQuestion is null ? enrichedQuestion : enrichedQuestion with { ContentRevision = ExamImportQuestionRevision.Of(savedQuestion) };
    }

    public async Task<ExamImportQuestionScoresDto> UpdateQuestionScoresAsync(
        Guid jobId,
        UpdateExamImportQuestionScoresInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (updateExamImportQuestionScoresInputValidator ?? new UpdateExamImportQuestionScoresValidator()).ValidateAndThrowAppAsync(input, cancellationToken);

        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);

        var job = await examImportJobRepository.GetByIdAsync(jobId, asNoTracking: false, cancellationToken);
        if (job is null || job.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy tiến trình nhập đề thi.");
        }

        if (job.TeacherId != teacher.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền chỉnh sửa điểm đề thi này.");
        }

        if (job.Status != ExamImportStatus.ReviewRequired)
        {
            throw new BadRequestException(
                "Chỉ có thể cập nhật điểm khi đề thi ở trạng thái chờ duyệt (ReviewRequired).",
                "INVALID_JOB_STATUS");
        }

        var scoreItems = input.Questions ?? [];
        if (scoreItems.Count == 0)
        {
            throw new BadRequestException(
                "Danh sách điểm câu hỏi không được để trống.",
                "INVALID_SCORE_BATCH");
        }

        if (scoreItems.GroupBy(item => item.QuestionId).Any(group => group.Count() > 1))
        {
            throw new BadRequestException(
                "Danh sách điểm câu hỏi có mã bị trùng lặp.",
                "INVALID_SCORE_BATCH");
        }

        var parsedResult = await ExamImportResultLoader.LoadAndParseResultAsync(
            job, objectStorageService, storageOptions.Value.BucketName, logger, cancellationToken);

        var existingCorrections = await examImportJobRepository.GetCorrectionsByJobIdAsync(jobId, cancellationToken);
        var mergedQuestions = ExamImportResultLoader.MergeQuestionsWithCorrections(
            jobId,
            parsedResult.Questions ?? [],
            existingCorrections,
            logger);

        ExamImportScoreRules.EnsureQuestionCountWithinCapacity(mergedQuestions.Count);

        var mergedIds = mergedQuestions.Select(q => q.QuestionId).ToHashSet();
        var payloadIds = scoreItems.Select(item => item.QuestionId).ToHashSet();
        if (payloadIds.Count != mergedIds.Count || !payloadIds.SetEquals(mergedIds))
        {
            throw new BadRequestException(
                "Payload điểm phải chứa đúng một lần tất cả câu hỏi của đề đang duyệt.",
                "INVALID_SCORE_BATCH");
        }

        decimal totalScore = 0m;
        foreach (var item in scoreItems)
        {
            ExamImportScoreRules.EnsureValidScoreIncrement(item.Score);
            totalScore += item.Score;
        }

        ExamImportScoreRules.EnsureTotalEqualsTen(totalScore);

        var scoreByQuestionId = scoreItems.ToDictionary(item => item.QuestionId, item => item.Score);
        var correctionByQuestionId = existingCorrections.ToDictionary(c => c.QuestionId);
        var now = DateTime.UtcNow;

        foreach (var question in mergedQuestions)
        {
            var newScore = scoreByQuestionId[question.QuestionId];
            if (correctionByQuestionId.TryGetValue(question.QuestionId, out var existing))
            {
                existing.Score = newScore;
                if (string.Equals(question.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
                {
                    var aligned = EssayRubricScoreNormalizer.AlignToQuestionScore(existing.Rubric, newScore);
                    // A rescaled barem is a new edit, so it must win over the old-score copy on the next sync.
                    existing.Rubric = aligned == existing.Rubric ? aligned : ImportRubricSync.Touch(aligned, now);
                }

                examImportJobRepository.UpdateCorrection(existing);
                continue;
            }

            await examImportJobRepository.AddCorrectionAsync(new ExamImportQuestionCorrection
            {
                CorrectionId = Guid.NewGuid(),
                JobId = jobId,
                QuestionId = question.QuestionId,
                Content = question.Content,
                QuestionType = question.QuestionType,
                Score = newScore,
                OrderIndex = question.OrderIndex,
                ChoicesJson = JsonSerializer.Serialize(question.Choices, JsonOptions),
                Explanation = question.Explanation,
                Rubric = question.Rubric,
                CurriculumNodeId = question.CurriculumNodeId,
                CognitiveLevel = QuestionTagPlan.TryParseLevel(question.CognitiveLevel, out var level) ? level : null,
                TagSource = Enum.TryParse<QuestionTagSource>(question.TagSource, out var source) ? source : null,
                TagConfidence = question.TagConfidence,
                TagConfirmed = question.TagConfirmed,
            }, cancellationToken);
        }

        examImportJobRepository.Update(job);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (TransactionConflictException)
        {
            throw new ConflictException(
                "Đề thi vừa được hiệu chỉnh hoặc xác nhận. Vui lòng tải lại trước khi sửa điểm.",
                "IMPORT_CORRECTION_CONFLICT");
        }

        logger.LogInformation(
            "Question scores updated for JobId={JobId}, QuestionCount={QuestionCount}, TeacherId={TeacherId}",
            jobId,
            scoreItems.Count,
            teacher.TeacherId);

        return new ExamImportQuestionScoresDto(
            JobId: jobId,
            TotalScore: ExamImportScoreRules.RequiredTotalScore,
            Questions: scoreItems
                .Select(item => new ExamImportQuestionScoreItemDto(item.QuestionId, item.Score))
                .ToList());
    }

    public async Task<ExamImportJobStatusDto> VerifyImportAsync(
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);

        var job = await examImportJobRepository.GetByIdAsync(jobId, asNoTracking: false, cancellationToken);
        if (job is null || job.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy tiến trình nhập đề thi.");
        }

        if (job.TeacherId != teacher.TeacherId)
        {
            logger.LogWarning(
                "Teacher {TeacherId} attempted to verify job {JobId} owned by teacher {OwnerTeacherId}",
                teacher.TeacherId, jobId, job.TeacherId);
            throw new ForbiddenException("Bạn không có quyền xác nhận đề thi này.");
        }

        if (job.Status == ExamImportStatus.Verified)
        {
            logger.LogInformation(
                "Idempotent verify: JobId={JobId} already in VERIFIED state", jobId);
            return await ToStatusDtoAsync(job, cancellationToken);
        }

        if (job.Status != ExamImportStatus.ReviewRequired)
        {
            throw new BadRequestException(
                $"Không thể xác nhận đề thi từ trạng thái '{job.Status}'. Chỉ có thể xác nhận khi ở trạng thái 'ReviewRequired'.",
                "INVALID_STATE_TRANSITION");
        }

        var parsedResult = await ExamImportResultLoader.LoadAndParseResultAsync(
            job, objectStorageService, storageOptions.Value.BucketName, logger, cancellationToken);

        var corrections = await examImportJobRepository.GetCorrectionsByJobIdAsync(jobId, cancellationToken);
        var mergedQuestions = ExamImportResultLoader.MergeQuestionsWithCorrections(
            jobId,
            parsedResult.Questions ?? [],
            corrections,
            logger,
            parsedResult.ReviewIssues);
        ExamImportResultLoader.ValidateQuestionsForPublication(mergedQuestions);

        job.MarkAsVerified();
        examImportJobRepository.Update(job);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (TransactionConflictException)
        {
            unitOfWork.ClearTrackedChanges();
            var currentJob = await examImportJobRepository.GetByIdAsync(
                jobId,
                asNoTracking: true,
                cancellationToken);
            if (currentJob?.Status == ExamImportStatus.Verified)
            {
                return await ToStatusDtoAsync(currentJob, cancellationToken);
            }

            throw new ConflictException(
                "Đề thi vừa được hiệu chỉnh hoặc thay đổi trạng thái. Vui lòng kiểm tra và xác nhận lại.",
                "IMPORT_VERIFY_CONFLICT");
        }

        logger.LogInformation(
            "Job verified: JobId={JobId}, QuestionCount={QuestionCount}, CorrectionCount={CorrectionCount}, TeacherId={TeacherId}",
            jobId, mergedQuestions.Count, corrections?.Count ?? 0, teacher.TeacherId);

        return await ToStatusDtoAsync(job, cancellationToken);
    }

    public async Task<ExamImportJobStatusDto> ReopenReviewAsync(
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);

        var job = await examImportJobRepository.GetByIdAsync(jobId, asNoTracking: false, cancellationToken);
        if (job is null || job.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy tiến trình nhập đề thi.");
        }

        if (job.TeacherId != teacher.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền mở lại đề thi này để chỉnh sửa.");
        }

        if (job.Status == ExamImportStatus.Published)
        {
            throw new BadRequestException(
                "Đề thi đã được xuất bản và không thể mở lại để chỉnh sửa.",
                "ASSIGNMENT_ALREADY_PUBLISHED");
        }

        if (job.AssignmentId is { } linkedAssignmentId)
        {
            var linkedAssignment = await assignmentRepository.GetAssignmentByIdAsync(
                linkedAssignmentId,
                includeQuestions: false,
                asNoTracking: true,
                cancellationToken);

            if (linkedAssignment is not null &&
                string.Equals(linkedAssignment.Status, AssignmentStatuses.Published, StringComparison.Ordinal))
            {
                throw new BadRequestException(
                    "Đề thi đã được xuất bản và không thể mở lại để chỉnh sửa.",
                    "ASSIGNMENT_ALREADY_PUBLISHED");
            }

            // Legacy seed/link to a Draft assignment: clear the link so Verified can reopen.
            if (job.Status == ExamImportStatus.Verified)
            {
                logger.LogInformation(
                    "Clearing non-published AssignmentId {AssignmentId} from job {JobId} before reopen.",
                    linkedAssignmentId,
                    jobId);
                job.AssignmentId = null;
            }
        }

        if (job.Status != ExamImportStatus.Verified)
        {
            throw new BadRequestException(
                $"Không thể mở lại đề thi từ trạng thái '{job.Status}'. Chỉ có thể mở lại khi ở trạng thái 'Verified'.",
                "INVALID_STATE_TRANSITION");
        }

        job.MarkAsReopenedForReview();

        examImportJobRepository.Update(job);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (TransactionConflictException)
        {
            throw new ConflictException(
                "Đề thi vừa được thay đổi trạng thái. Vui lòng tải lại trước khi mở lại.",
                "IMPORT_CORRECTION_CONFLICT");
        }

        logger.LogInformation(
            "Job reopened for review: JobId={JobId}, TeacherId={TeacherId}",
            jobId,
            teacher.TeacherId);

        return await ToStatusDtoAsync(job, cancellationToken);
    }

    // Verify and reopen answer with the same status shape as GetJobStatusAsync, ClassId included,
    // so the review screen keeps the class it needs for publishing after either action.
    private async Task<ExamImportJobStatusDto> ToStatusDtoAsync(
        ExamImportJob job,
        CancellationToken cancellationToken) => new(
        job.JobId,
        job.Status.ToApiValue(),
        job.Progress,
        job.CurrentStage,
        !string.IsNullOrWhiteSpace(job.PreviewKey),
        job.CompletedAt,
        null,
        await ResolveJobClassIdAsync(job, cancellationToken));
}
