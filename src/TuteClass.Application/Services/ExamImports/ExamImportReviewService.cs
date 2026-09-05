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

        if (input.Score is <= 0 or > 999.99m)
        {
            throw new BadRequestException("Điểm câu hỏi không hợp lệ.", "INVALID_QUESTION_SCORE");
        }

        if (input.Choices is null || input.Choices.Count < 2)
        {
            throw new BadRequestException("Câu hỏi trắc nghiệm phải có ít nhất 2 phương án lựa chọn.", "INVALID_CHOICES_COUNT");
        }

        if (input.Choices.Any(choice => string.IsNullOrWhiteSpace(choice.Content)))
        {
            throw new BadRequestException("Nội dung các phương án lựa chọn không được để trống.", "EMPTY_CHOICE_CONTENT");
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

        var parsedResult = await ExamImportResultLoader.LoadAndParseResultAsync(
            job, objectStorageService, storageOptions.Value.BucketName, logger, cancellationToken);

        var normalizedQuestions = ExamImportResultLoader.MergeQuestionsWithCorrections(
            jobId,
            parsedResult.Questions ?? [],
            [],
            logger);
        var originalQuestion = normalizedQuestions.FirstOrDefault(question => question.QuestionId == questionId);
        if (originalQuestion is null)
        {
            throw new NotFoundException("Câu hỏi không thuộc kết quả nhập đề thi này.");
        }

        var questionType = string.IsNullOrWhiteSpace(input.QuestionType)
            ? originalQuestion.QuestionType
            : input.QuestionType.Trim().ToUpperInvariant();
        if (!string.Equals(questionType, "MCQ", StringComparison.Ordinal))
        {
            throw new BadRequestException(
                "Day 2 chỉ hỗ trợ câu hỏi MCQ có thể chấm tự động.",
                "UNSUPPORTED_QUESTION_TYPE");
        }

        var score = input.Score ?? originalQuestion.Score;
        var orderIndex = input.OrderIndex ?? originalQuestion.OrderIndex;
        if (orderIndex <= 0)
        {
            throw new BadRequestException("Thứ tự câu hỏi không hợp lệ.", "INVALID_QUESTION_ORDER");
        }

        var sanitizedChoices = (input.Choices ?? [])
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
                Explanation = input.Explanation?.Trim(),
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
            existingCorrection.Explanation = input.Explanation?.Trim();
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
            Explanation: input.Explanation?.Trim(),
            Choices: sanitizedChoices,
            ReviewIssues: [],
            Sequence: originalQuestion.Sequence ?? orderIndex,
            ContentFormat: originalQuestion.ContentFormat,
            ImageKey: originalQuestion.ImageKey,
            ImageUrl: originalQuestion.ImageUrl,
            SourceBlockIds: originalQuestion.SourceBlockIds);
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

    private static ExamImportJobStatusDto ToStatusDto(ExamImportJob job) => new(
        job.JobId,
        job.Status.ToApiValue(),
        job.Progress,
        job.CurrentStage,
        !string.IsNullOrWhiteSpace(job.PreviewKey),
        job.CompletedAt,
        null);
}
