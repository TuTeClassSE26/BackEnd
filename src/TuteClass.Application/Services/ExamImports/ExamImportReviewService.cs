using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.ExamImports.Models;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.ExamImports;

public sealed class ExamImportReviewService(
    ICurrentUser currentUser,
    IUserRepository userRepository,
    IExamImportJobRepository examImportJobRepository,
    IAssignmentRepository assignmentRepository,
    IUnitOfWork unitOfWork,
    IObjectStorageService objectStorageService,
    IOptions<ObjectStorageOptions> storageOptions,
    ILogger<ExamImportReviewService> logger) : IExamImportReviewService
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
            parsedResult.ReviewIssues);

        var artifactBucket = job.ResultBucket ?? storageOptions.Value.BucketName;
        mergedQuestions = await ExamImportResultLoader.EnrichQuestionImageUrlsAsync(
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

        return new ExamImportReviewDto(
            JobId: job.JobId,
            Status: job.Status.ToApiValue(),
            ExamName: job.ExamName,
            SubjectId: job.SubjectId,
            GradeId: job.GradeId,
            SessionId: job.SessionId,
            PreviewUrl: previewUrl,
            PreviewReference: job.PreviewKey,
            Questions: mergedQuestions,
            ReviewIssues: globalIssues,
            DurationMinutes: parsedResult.DurationMinutes is > 0
                ? parsedResult.DurationMinutes
                : null);
    }

    public async Task<ExamImportReviewQuestionDto> UpdateQuestionAsync(
        Guid jobId,
        Guid questionId,
        UpdateExamImportQuestionInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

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
            logger);
        var originalQuestion = mergedQuestions.FirstOrDefault(question => question.QuestionId == questionId);
        if (originalQuestion is null)
        {
            throw new NotFoundException("Câu hỏi không thuộc kết quả nhập đề thi này.");
        }

        if (input.Score is { } requestedScore && requestedScore != originalQuestion.Score)
        {
            throw new BadRequestException(
                "Điểm câu hỏi phải được cập nhật qua API batch question-scores.",
                "SCORE_UPDATE_REQUIRES_BATCH");
        }

        var questionType = string.IsNullOrWhiteSpace(input.QuestionType)
            ? originalQuestion.QuestionType
            : input.QuestionType.Trim().ToUpperInvariant();
        if (questionType is not ("MCQ" or "ESSAY"))
        {
            throw new BadRequestException(
                "Chỉ hỗ trợ câu hỏi MCQ hoặc ESSAY.",
                "UNSUPPORTED_QUESTION_TYPE");
        }

        var score = originalQuestion.Score;
        var orderIndex = input.OrderIndex ?? originalQuestion.OrderIndex;
        if (orderIndex <= 0)
        {
            throw new BadRequestException("Thứ tự câu hỏi không hợp lệ.", "INVALID_QUESTION_ORDER");
        }

        List<ExamImportReviewChoiceDto> sanitizedChoices;
        string? explanation;
        if (string.Equals(questionType, "ESSAY", StringComparison.Ordinal))
        {
            if (input.Choices is { Count: > 0 })
            {
                throw new BadRequestException(
                    "Câu hỏi tự luận không được có phương án lựa chọn.",
                    "ESSAY_CHOICES_NOT_ALLOWED");
            }

            sanitizedChoices = [];
            explanation = null;
        }
        else
        {
            if (input.Choices is null || input.Choices.Count < 2)
            {
                throw new BadRequestException(
                    "Câu hỏi trắc nghiệm phải có ít nhất 2 phương án lựa chọn.",
                    "INVALID_CHOICES_COUNT");
            }

            if (input.Choices.Any(choice => string.IsNullOrWhiteSpace(choice.Content)))
            {
                throw new BadRequestException(
                    "Nội dung các phương án lựa chọn không được để trống.",
                    "EMPTY_CHOICE_CONTENT");
            }

            var correctAnswerCount = input.Choices.Count(choice => choice.IsCorrect);
            if (correctAnswerCount == 0)
            {
                throw new BadRequestException(
                    "Câu hỏi MCQ phải có một đáp án đúng.",
                    "NO_CORRECT_ANSWER");
            }

            if (correctAnswerCount > 1)
            {
                throw new BadRequestException(
                    "Câu hỏi MCQ chỉ được có một đáp án đúng.",
                    "MULTIPLE_CORRECT_ANSWERS");
            }

            sanitizedChoices = input.Choices
                .Select((c, idx) => new ExamImportReviewChoiceDto(
                    OptionId: c.OptionId ?? Guid.NewGuid(),
                    Content: c.Content.Trim(),
                    IsCorrect: c.IsCorrect,
                    OrderIndex: c.OrderIndex > 0 ? c.OrderIndex : idx + 1,
                    Label: string.IsNullOrWhiteSpace(c.Label)
                        ? ((char)('A' + Math.Clamp(idx, 0, 25))).ToString()
                        : c.Label.Trim().ToUpperInvariant()))
                .ToList();

            if (sanitizedChoices.GroupBy(choice => choice.OptionId).Any(group => group.Count() > 1) ||
                sanitizedChoices.GroupBy(choice => choice.OrderIndex).Any(group => group.Count() > 1))
            {
                throw new BadRequestException(
                    "Mã hoặc thứ tự phương án không được trùng lặp.",
                    "DUPLICATE_CHOICE_ID_OR_ORDER");
            }

            explanation = input.Explanation?.Trim();
        }

        var choicesJson = JsonSerializer.Serialize(sanitizedChoices, JsonOptions);

        var existingCorrection = await examImportJobRepository.GetCorrectionAsync(jobId, questionId, cancellationToken);
        var isNewCorrection = existingCorrection is null;

        if (isNewCorrection)
        {
            var correction = new ExamImportQuestionCorrection
            {
                CorrectionId = Guid.NewGuid(),
                JobId = jobId,
                QuestionId = questionId,
                Content = input.Content.Trim(),
                QuestionType = questionType,
                Score = score,
                OrderIndex = orderIndex,
                ChoicesJson = choicesJson,
                Explanation = explanation,
                CreatedAt = DateTime.UtcNow,
                CreatedByUserId = currentUser.UserId
            };
            await examImportJobRepository.AddCorrectionAsync(correction, cancellationToken);
        }
        else
        {
            existingCorrection!.Content = input.Content.Trim();
            existingCorrection.QuestionType = questionType;
            existingCorrection.Score = score;
            existingCorrection.OrderIndex = orderIndex;
            existingCorrection.ChoicesJson = choicesJson;
            existingCorrection.Explanation = explanation;
            existingCorrection.UpdatedAt = DateTime.UtcNow;
            existingCorrection.UpdatedByUserId = currentUser.UserId;
            examImportJobRepository.UpdateCorrection(existingCorrection);
        }

        // Serialize correction against verify/publish. The job token is updated in
        // the same SaveChanges transaction as the correction row.
        job.UpdatedAt = DateTime.UtcNow;
        examImportJobRepository.Update(job);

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

        return new ExamImportReviewQuestionDto(
            QuestionId: questionId,
            OrderIndex: orderIndex,
            QuestionType: questionType,
            Content: input.Content.Trim(),
            Score: score,
            Explanation: explanation,
            Choices: sanitizedChoices,
            ReviewIssues: [],
            Sequence: originalQuestion.Sequence ?? orderIndex,
            ContentFormat: originalQuestion.ContentFormat,
            ImageKey: originalQuestion.ImageKey,
            ImageUrl: originalQuestion.ImageUrl,
            SourceBlockIds: originalQuestion.SourceBlockIds);
    }

    public async Task<ExamImportQuestionScoresDto> UpdateQuestionScoresAsync(
        Guid jobId,
        UpdateExamImportQuestionScoresInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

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
                existing.UpdatedAt = now;
                existing.UpdatedByUserId = currentUser.UserId;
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
                CreatedAt = now,
                CreatedByUserId = currentUser.UserId
            }, cancellationToken);
        }

        job.UpdatedAt = now;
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
            return new ExamImportJobStatusDto(
                job.JobId,
                job.Status.ToApiValue(),
                job.Progress,
                job.CurrentStage,
                !string.IsNullOrWhiteSpace(job.PreviewKey),
                job.CompletedAt,
                null);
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
                return ToStatusDto(currentJob);
            }

            throw new ConflictException(
                "Đề thi vừa được hiệu chỉnh hoặc thay đổi trạng thái. Vui lòng kiểm tra và xác nhận lại.",
                "IMPORT_VERIFY_CONFLICT");
        }

        logger.LogInformation(
            "Job verified: JobId={JobId}, QuestionCount={QuestionCount}, CorrectionCount={CorrectionCount}, TeacherId={TeacherId}",
            jobId, mergedQuestions.Count, corrections?.Count ?? 0, teacher.TeacherId);

        return ToStatusDto(job);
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
        job.UpdatedAt = DateTime.UtcNow;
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

        return ToStatusDto(job);
    }

    private static ExamImportJobStatusDto ToStatusDto(ExamImportJob job) => new(
        job.JobId,
        job.Status.ToApiValue(),
        job.Progress,
        job.CurrentStage,
        !string.IsNullOrWhiteSpace(job.PreviewKey),
        job.CompletedAt,
        null);
}
