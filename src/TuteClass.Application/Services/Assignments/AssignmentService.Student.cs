using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    public async Task<IReadOnlyList<StudentExamSummaryDto>> GetPublishedExamsAsync(
        CancellationToken cancellationToken = default)
        => await GetPublishedExamsCoreAsync(null, cancellationToken);

    public async Task<IReadOnlyList<StudentExamSummaryDto>> GetPublishedExamsAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
        => await GetPublishedExamsCoreAsync(classId, cancellationToken);

    private async Task<IReadOnlyList<StudentExamSummaryDto>> GetPublishedExamsCoreAsync(
        Guid? classId,
        CancellationToken cancellationToken)
    {
        var student = await RequireStudentAsync(cancellationToken);

        if (classId.HasValue)
        {
            var isEnrolled = await assignmentRepository.IsStudentEnrolledInClassAsync(
                classId.Value,
                student.StudentId,
                cancellationToken);

            if (!isEnrolled)
            {
                throw new ForbiddenException("Bạn không có quyền xem bài thi của lớp học này.");
            }
        }

        var assignments = classId.HasValue
            ? await assignmentRepository.GetPublishedExamsForStudentAsync(
                student.StudentId,
                classId.Value,
                cancellationToken)
            : await assignmentRepository.GetPublishedExamsForStudentAsync(
                student.StudentId,
                cancellationToken);

        return assignments
            .Where(assignment =>
                !assignment.IsDeleted &&
                assignment.IsExam &&
                assignment.Status == AssignmentStatuses.Published)
            .Select(a =>
            {
                var latestAttempt = (a.Attempts ?? []).OrderByDescending(at => at.StartedAt).FirstOrDefault();
                var attemptStatus = latestAttempt?.Status ?? "NotStarted";

                return new StudentExamSummaryDto(
                    ExamId: a.AssignmentId,
                    ClassId: a.ClassId,
                    Name: a.Title,
                    Description: a.Description,
                    ClassName: a.Class?.ClassName ?? string.Empty,
                    SubjectName: a.Class?.Subject?.SubjectName ?? string.Empty,
                    QuestionCount: a.Questions?.Count ?? 0,
                    DurationMinutes: a.DurationMinutes,
                    TotalScore: a.TotalScore,
                    AvailableFrom: a.CreatedAt,
                    AvailableUntil: a.Deadline,
                    AttemptStatus: attemptStatus,
                    LatestAttemptId: latestAttempt?.AttemptId);
            }).ToList();
    }

    public async Task<StudentExamDetailDto> GetExamDetailAsync(
        Guid examId,
        CancellationToken cancellationToken = default)
    {
        var student = await RequireStudentAsync(cancellationToken);
        var assignment = await assignmentRepository.GetAssignmentByIdAsync(
            examId,
            includeQuestions: true,
            asNoTracking: true,
            cancellationToken);

        if (assignment is null || assignment.IsDeleted || !assignment.IsExam ||
            assignment.Status != AssignmentStatuses.Published)
        {
            throw new NotFoundException("Không tìm thấy bài thi hoặc bài thi chưa được phát hành.");
        }

        var isEnrolled = await assignmentRepository.IsStudentEnrolledInClassAsync(
            assignment.ClassId,
            student.StudentId,
            cancellationToken);

        if (!isEnrolled)
        {
            throw new ForbiddenException("Bạn không có quyền truy cập bài thi của lớp học này.");
        }

        var attempts = await assignmentRepository.GetAttemptsByAssignmentAndStudentAsync(
            examId,
            student.StudentId,
            cancellationToken);

        var latestAttempt = attempts.FirstOrDefault();
        var attemptStatus = latestAttempt?.Status ?? "NotStarted";

        return new StudentExamDetailDto(
            ExamId: assignment.AssignmentId,
            ClassId: assignment.ClassId,
            Name: assignment.Title,
            Description: assignment.Description,
            ClassName: assignment.Class?.ClassName ?? string.Empty,
            SubjectName: assignment.Class?.Subject?.SubjectName ?? string.Empty,
            DurationMinutes: assignment.DurationMinutes,
            QuestionCount: assignment.Questions?.Count ?? 0,
            TotalScore: assignment.TotalScore,
            AvailableFrom: assignment.CreatedAt,
            AvailableUntil: assignment.Deadline,
            AttemptStatus: attemptStatus,
            CurrentAttemptId: latestAttempt?.AttemptId);
    }

    public async Task<StudentAttemptStartDto> StartAttemptAsync(
        Guid examId,
        CancellationToken cancellationToken = default)
    {
        var student = await RequireStudentAsync(cancellationToken);
        var assignment = await assignmentRepository.GetAssignmentByIdAsync(
            examId,
            includeQuestions: false,
            asNoTracking: true,
            cancellationToken);

        if (assignment is null || assignment.IsDeleted || !assignment.IsExam ||
            assignment.Status != AssignmentStatuses.Published)
        {
            throw new NotFoundException("Không tìm thấy bài thi hoặc bài thi chưa được phát hành.");
        }

        var isEnrolled = await assignmentRepository.IsStudentEnrolledInClassAsync(
            assignment.ClassId,
            student.StudentId,
            cancellationToken);

        if (!isEnrolled)
        {
            throw new ForbiddenException("Bạn không có quyền tham gia bài thi của lớp học này.");
        }

        var now = DateTime.UtcNow;
        if (assignment.Deadline.HasValue && now > assignment.Deadline.Value)
        {
            throw new BadRequestException("Đã quá hạn thời gian làm bài thi này.", "EXAM_DEADLINE_EXPIRED");
        }

        if (assignment.DurationMinutes is <= 0)
        {
            throw new BadRequestException("Thời lượng bài thi không hợp lệ.", "INVALID_EXAM_DURATION");
        }

        if (assignment.DurationMinutes is null && assignment.Deadline is null)
        {
            throw new BadRequestException(
                "Bài thi không có hạn làm bài hoặc thời lượng hợp lệ.",
                "INVALID_EXAM_DURATION");
        }

        var durationMinutes = assignment.DurationMinutes;

        // Check for active attempt to resume
        var activeAttempt = await assignmentRepository.GetActiveAttemptAsync(
            examId,
            student.StudentId,
            cancellationToken);

        if (activeAttempt is not null)
        {
            var expiresAt = ResolveExpiresAt(activeAttempt, assignment);
            if (now <= expiresAt)
            {
                logger.LogInformation(
                    "Resuming active attempt {AttemptId} for student {StudentId}",
                    activeAttempt.AttemptId,
                    student.StudentId);

                return new StudentAttemptStartDto(
                    AttemptId: activeAttempt.AttemptId,
                    ExamId: assignment.AssignmentId,
                    ExamName: assignment.Title,
                    StartedAt: activeAttempt.StartedAt,
                    ExpiresAt: expiresAt,
                    DurationMinutes: durationMinutes,
                    Status: activeAttempt.Status);
            }

            logger.LogWarning(
                "Auto-expiring stale attempt {AttemptId} for student {StudentId} on exam {ExamId}. StartedAt={StartedAt}, ExpiredAt={ExpiresAt}",
                activeAttempt.AttemptId, student.StudentId, examId, activeAttempt.StartedAt, expiresAt);

            var detailedAttempt = await assignmentRepository.GetAttemptByIdAsync(
                activeAttempt.AttemptId,
                includeDetails: true,
                asNoTracking: false,
                cancellationToken);
            if (detailedAttempt is not null)
            {
                await FinalizeTimedOutAttemptAsync(detailedAttempt, expiresAt, cancellationToken);
            }

            throw new ConflictException("Bạn đã hết thời gian cho lượt làm bài này.", "ATTEMPT_ALREADY_COMPLETED");
        }

        // Single attempt check: if student already submitted or graded
        var previousAttempts = await assignmentRepository.GetAttemptsByAssignmentAndStudentAsync(
            examId,
            student.StudentId,
            cancellationToken);

        if (previousAttempts.Any(at => at.Status is AttemptStatuses.Submitted or AttemptStatuses.Graded or AttemptStatuses.Expired))
        {
            throw new ConflictException("Bạn đã hoàn thành lượt làm bài thi này.", "ATTEMPT_ALREADY_COMPLETED");
        }

        var expiresAtForNewAttempt = ResolveExpiresAtFromStart(now, assignment);
        var attempt = new AssignmentAttempt
        {
            AttemptId = Guid.NewGuid(),
            AssignmentId = examId,
            StudentId = student.StudentId,
            StartedAt = now,
            ExpiresAt = expiresAtForNewAttempt,
            Status = AttemptStatuses.InProgress,
            CreatedAt = now
        };

        await assignmentRepository.AddAttemptAsync(attempt, cancellationToken);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConflictException exception) when (exception.Code == "ATTEMPT_ALREADY_EXISTS")
        {
            unitOfWork.ClearTrackedChanges();
            var concurrentAttempt = await assignmentRepository.GetActiveAttemptAsync(
                examId,
                student.StudentId,
                cancellationToken);
            if (concurrentAttempt is not null)
            {
                var concurrentExpiresAt = ResolveExpiresAt(concurrentAttempt, assignment);
                return new StudentAttemptStartDto(
                    concurrentAttempt.AttemptId,
                    assignment.AssignmentId,
                    assignment.Title,
                    concurrentAttempt.StartedAt,
                    concurrentExpiresAt,
                    durationMinutes,
                    concurrentAttempt.Status);
            }

            throw;
        }

        logger.LogInformation(
            "Created new exam attempt {AttemptId} for exam {ExamId} and student {StudentId}",
            attempt.AttemptId,
            examId,
            student.StudentId);

        return new StudentAttemptStartDto(
            AttemptId: attempt.AttemptId,
            ExamId: assignment.AssignmentId,
            ExamName: assignment.Title,
            StartedAt: attempt.StartedAt,
            ExpiresAt: expiresAtForNewAttempt,
            DurationMinutes: durationMinutes,
            Status: attempt.Status);
    }

    public async Task<StudentAttemptDto> GetAttemptQuestionsAsync(
        Guid attemptId,
        CancellationToken cancellationToken = default)
    {
        var student = await RequireStudentAsync(cancellationToken);
        var attempt = await assignmentRepository.GetAttemptByIdAsync(
            attemptId,
            includeDetails: true,
            asNoTracking: false,
            cancellationToken);

        if (attempt is null || attempt.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy lượt làm bài thi.");
        }

        if (attempt.StudentId != student.StudentId)
        {
            logger.LogWarning(
                "IDOR blocked: Student {StudentId} attempted to access attempt {AttemptId} owned by student {OwnerStudentId}",
                student.StudentId, attemptId, attempt.StudentId);
            throw new ForbiddenException("Bạn không có quyền truy cập lượt làm bài của học sinh khác.");
        }

        var durationMinutes = attempt.Assignment.DurationMinutes;
        var expiresAt = ResolveExpiresAt(attempt, attempt.Assignment);

        if (attempt.Status == AttemptStatuses.InProgress && DateTime.UtcNow > expiresAt)
        {
            logger.LogWarning(
                "Auto-expiring attempt {AttemptId} on questions fetch. StudentId={StudentId}, ExamId={ExamId}",
                attemptId, student.StudentId, attempt.AssignmentId);
            attempt = await FinalizeTimedOutAttemptAsync(attempt, expiresAt, cancellationToken);
        }

        // CRITICAL SECURITY: Questions DTO strictly strips IsCorrect, AnswerKey, AI metadata!
        var studentQuestions = attempt.Assignment.Questions
            .OrderBy(q => q.OrderIndex)
            .Select(q => new StudentQuestionDto(
                QuestionId: q.QuestionId,
                OrderIndex: q.OrderIndex,
                QuestionType: q.QuestionType,
                Content: q.Content,
                Score: q.Score,
                Choices: q.Options
                    .OrderBy(o => o.OrderIndex)
                    .Select(o => new StudentChoiceDto(
                        OptionId: o.OptionId,
                        Content: o.Content,
                        OrderIndex: o.OrderIndex))
                    .ToList()))
            .ToList();

        var savedAnswers = attempt.StudentAnswers
            .Select(a => new StudentSavedAnswerDto(
                QuestionId: a.QuestionId,
                SelectedOptionId: a.SelectedOptionId,
                AnswerText: a.AnswerText,
                Attachments: null))
            .ToList();

        var figureMaps = await PresignAttemptFigureUrlsAsync(
            attempt.AssignmentId,
            studentQuestions,
            durationMinutes,
            cancellationToken);

        var attachmentsByQuestionId = await PresignStudentAnswerAttachmentsAsync(
            attempt.StudentAnswers,
            ResolveAttemptPresignExpiry(durationMinutes),
            cancellationToken);

        savedAnswers = savedAnswers
            .Select(answer => answer with
            {
                Attachments = attachmentsByQuestionId.TryGetValue(answer.QuestionId, out var files)
                    ? files
                    : null
            })
            .ToList();

        return new StudentAttemptDto(
            AttemptId: attempt.AttemptId,
            ExamId: attempt.AssignmentId,
            ExamTitle: attempt.Assignment.Title,
            StartedAt: attempt.StartedAt,
            ExpiresAt: expiresAt,
            DurationMinutes: durationMinutes,
            Status: attempt.Status,
            Questions: studentQuestions,
            SavedAnswers: savedAnswers,
            FigureUrls: figureMaps.FigureUrls.Count == 0 ? null : figureMaps.FigureUrls,
            FigurePreviewUrls: figureMaps.FigurePreviewUrls.Count == 0 ? null : figureMaps.FigurePreviewUrls);
    }

    private async Task<(IReadOnlyDictionary<string, string> FigureUrls, IReadOnlyDictionary<string, string> FigurePreviewUrls)> PresignAttemptFigureUrlsAsync(
        Guid assignmentId,
        IReadOnlyList<StudentQuestionDto> questions,
        int? durationMinutes,
        CancellationToken cancellationToken)
    {
        var empty = (
            FigureUrls: (IReadOnlyDictionary<string, string>)new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            FigurePreviewUrls: (IReadOnlyDictionary<string, string>)new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

        var importJob = await examImportJobRepository.GetByAssignmentIdAsync(assignmentId, cancellationToken);
        if (importJob is null)
        {
            return empty;
        }

        var bucket = string.IsNullOrWhiteSpace(importJob.ResultBucket)
            ? storageOptions.Value.BucketName
            : importJob.ResultBucket;
        if (string.IsNullOrWhiteSpace(bucket))
        {
            return empty;
        }

        var reviewQuestions = questions.Select(question => new ExamImportReviewQuestionDto(
            QuestionId: question.QuestionId,
            OrderIndex: question.OrderIndex,
            QuestionType: question.QuestionType,
            Content: question.Content,
            Score: question.Score,
            Explanation: null,
            Choices: question.Choices.Select(choice => new ExamImportReviewChoiceDto(
                OptionId: choice.OptionId,
                Content: choice.Content,
                IsCorrect: false,
                OrderIndex: choice.OrderIndex ?? 0)).ToList(),
            ReviewIssues: [])).ToList();

        var expiry = ResolveAttemptPresignExpiry(durationMinutes);
        var figureUrls = await ExamImportResultLoader.PresignFigureUrlsAsync(
            importJob.JobId,
            bucket,
            objectStorageService,
            reviewQuestions,
            expiry,
            logger,
            cancellationToken);

        var previewUrls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var filename in figureUrls.Keys)
        {
            if (!ExamImportStorageKeyHelper.TryBuildSiblingPreviewKey(filename, out var previewName))
            {
                continue;
            }

            var previewKey = ExamImportStorageKeyHelper.BuildFigureKey(importJob.JobId, previewName);
            var previewUrl = await PresignIfExistsAsync(bucket, previewKey, expiry, cancellationToken);
            if (!string.IsNullOrWhiteSpace(previewUrl))
            {
                previewUrls[filename] = previewUrl;
            }
        }

        return (figureUrls, previewUrls);
    }

    private async Task<IReadOnlyDictionary<Guid, IReadOnlyList<StudentAnswerAttachmentDto>>> PresignStudentAnswerAttachmentsAsync(
        IEnumerable<StudentAnswer> answers,
        TimeSpan expiry,
        CancellationToken cancellationToken)
    {
        var bucket = storageOptions.Value.BucketName;
        var result = new Dictionary<Guid, IReadOnlyList<StudentAnswerAttachmentDto>>();
        if (string.IsNullOrWhiteSpace(bucket))
        {
            return result;
        }

        foreach (var answer in answers)
        {
            var files = new List<StudentAnswerAttachmentDto>();
            foreach (var attachment in answer.Attachments.Where(item => !item.IsDeleted).OrderBy(item => item.CreatedAt))
            {
                var url = await PresignIfExistsAsync(bucket, attachment.ObjectKey, expiry, cancellationToken);
                if (string.IsNullOrWhiteSpace(url))
                {
                    continue;
                }

                string? previewUrl = null;
                if (!string.IsNullOrWhiteSpace(attachment.PreviewKey))
                {
                    previewUrl = await PresignIfExistsAsync(bucket, attachment.PreviewKey, expiry, cancellationToken);
                }

                files.Add(new StudentAnswerAttachmentDto(
                    AttachmentId: attachment.AttachmentId,
                    FileName: attachment.FileName,
                    OriginalName: attachment.OriginalName,
                    ContentType: attachment.ContentType,
                    SizeBytes: attachment.SizeBytes,
                    Url: url,
                    PreviewUrl: previewUrl));
            }

            if (files.Count > 0)
            {
                result[answer.QuestionId] = files;
            }
        }

        return result;
    }

    public Task SaveAnswerAsync(
        Guid attemptId,
        Guid questionId,
        SaveStudentAnswerInput input,
        CancellationToken cancellationToken = default)
        => SaveAnswerCoreAsync(attemptId, questionId, input, allowConcurrencyRetry: true, cancellationToken);

    private async Task SaveAnswerCoreAsync(
        Guid attemptId,
        Guid questionId,
        SaveStudentAnswerInput input,
        bool allowConcurrencyRetry,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var student = await RequireStudentAsync(cancellationToken);
        var attempt = await assignmentRepository.GetAttemptByIdAsync(
            attemptId,
            includeDetails: true,
            asNoTracking: false,
            cancellationToken);

        if (attempt is null || attempt.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy lượt làm bài thi.");
        }

        if (attempt.StudentId != student.StudentId)
        {
            logger.LogWarning(
                "IDOR blocked: Student {StudentId} attempted to save answer on attempt {AttemptId} owned by student {OwnerStudentId}",
                student.StudentId, attemptId, attempt.StudentId);
            throw new ForbiddenException("Bạn không có quyền lưu câu trả lời cho lượt làm bài của học sinh khác.");
        }

        if (attempt.Status is AttemptStatuses.Submitted or AttemptStatuses.Graded)
        {
            throw new BadRequestException("Bài thi đã được nộp, không thể thay đổi câu trả lời.", "ATTEMPT_SUBMITTED");
        }

        if (attempt.Status == AttemptStatuses.Expired)
        {
            throw new BadRequestException("Thời gian làm bài đã kết thúc.", "ATTEMPT_EXPIRED");
        }

        if (attempt.Status != AttemptStatuses.InProgress)
        {
            throw new BadRequestException("Lượt làm bài không ở trạng thái có thể ghi câu trả lời.", "INVALID_ATTEMPT_STATUS");
        }

        var expiresAt = ResolveExpiresAt(attempt, attempt.Assignment);
        if (DateTime.UtcNow > expiresAt)
        {
            if (attempt.Status == AttemptStatuses.InProgress)
            {
                logger.LogWarning(
                    "Auto-finalizing attempt {AttemptId} on answer save. StudentId={StudentId}, QuestionId={QuestionId}",
                    attemptId, student.StudentId, questionId);
                attempt = await FinalizeTimedOutAttemptAsync(attempt, expiresAt, cancellationToken);
            }

            if (attempt.Status is AttemptStatuses.Submitted or AttemptStatuses.Graded)
            {
                throw new BadRequestException("Bài thi đã được nộp, không thể thay đổi câu trả lời.", "ATTEMPT_SUBMITTED");
            }

            throw new BadRequestException("Thời gian làm bài đã kết thúc.", "ATTEMPT_EXPIRED");
        }

        var question = attempt.Assignment.Questions.FirstOrDefault(q => q.QuestionId == questionId);
        if (question is null)
        {
            throw new BadRequestException("Câu hỏi không thuộc đề thi này.", "INVALID_QUESTION");
        }

        var isEssay = string.Equals(question.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase);
        if (isEssay)
        {
            if (input.SelectedOptionId.HasValue)
            {
                throw new BadRequestException(
                    "Câu hỏi tự luận không được chọn phương án.",
                    "ESSAY_OPTION_NOT_ALLOWED");
            }
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(input.AnswerText))
            {
                throw new BadRequestException(
                    "Câu hỏi trắc nghiệm không được nhập văn bản.",
                    "MCQ_ANSWER_TEXT_NOT_ALLOWED");
            }

            if (input.SelectedOptionId.HasValue)
            {
                var choiceExists = question.Options.Any(o => o.OptionId == input.SelectedOptionId.Value);
                if (!choiceExists)
                {
                    throw new BadRequestException("Phương án lựa chọn không thuộc câu hỏi này.", "INVALID_CHOICE");
                }
            }
        }

        var normalizedAnswerText = isEssay
            ? input.AnswerText?.Trim() ?? string.Empty
            : null;

        var existingAnswer = await assignmentRepository.GetStudentAnswerAsync(
            attemptId,
            questionId,
            cancellationToken);

        if (existingAnswer is null)
        {
            var answer = new StudentAnswer
            {
                AnswerId = Guid.NewGuid(),
                AttemptId = attemptId,
                QuestionId = questionId,
                SelectedOptionId = isEssay ? null : input.SelectedOptionId,
                AnswerText = normalizedAnswerText,
                CreatedAt = DateTime.UtcNow
            };
            await assignmentRepository.AddStudentAnswerAsync(answer, cancellationToken);
        }
        else
        {
            existingAnswer.SelectedOptionId = isEssay ? null : input.SelectedOptionId;
            existingAnswer.AnswerText = normalizedAnswerText;
            existingAnswer.UpdatedAt = DateTime.UtcNow;
            assignmentRepository.UpdateStudentAnswer(existingAnswer);
        }

        // Touch the attempt concurrency token in the same transaction as the answer.
        // A simultaneous submit must either include this answer or win and make the
        // retry observe a terminal state.
        attempt.UpdatedAt = DateTime.UtcNow;
        assignmentRepository.UpdateAttempt(attempt);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConflictException exception) when (
            exception.Code == "ANSWER_WRITE_CONFLICT" && allowConcurrencyRetry)
        {
            unitOfWork.ClearTrackedChanges();
            await SaveAnswerCoreAsync(
                attemptId,
                questionId,
                input,
                allowConcurrencyRetry: false,
                cancellationToken);
        }
        catch (TransactionConflictException) when (allowConcurrencyRetry)
        {
            unitOfWork.ClearTrackedChanges();
            await SaveAnswerCoreAsync(
                attemptId,
                questionId,
                input,
                allowConcurrencyRetry: false,
                cancellationToken);
        }
        catch (ConflictException exception) when (exception.Code == "ANSWER_WRITE_CONFLICT")
        {
            throw new ConflictException("Câu trả lời vừa được thay đổi. Vui lòng thử lại.", "ANSWER_WRITE_CONFLICT");
        }
        catch (TransactionConflictException)
        {
            throw new ConflictException("Lượt làm bài vừa thay đổi. Vui lòng tải lại.", "ANSWER_STATE_CONFLICT");
        }
    }

    public Task<StudentAttemptResultDto> SubmitAttemptAsync(
        Guid attemptId,
        CancellationToken cancellationToken = default)
        => SubmitAttemptCoreAsync(attemptId, allowConcurrencyRetry: true, cancellationToken);

    private async Task<StudentAttemptResultDto> SubmitAttemptCoreAsync(
        Guid attemptId,
        bool allowConcurrencyRetry,
        CancellationToken cancellationToken)
    {
        var student = await RequireStudentAsync(cancellationToken);
        var attempt = await assignmentRepository.GetAttemptByIdAsync(
            attemptId,
            includeDetails: true,
            asNoTracking: false,
            cancellationToken);

        if (attempt is null || attempt.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy lượt làm bài thi.");
        }

        if (attempt.StudentId != student.StudentId)
        {
            logger.LogWarning(
                "IDOR blocked: Student {StudentId} attempted to submit attempt {AttemptId} owned by student {OwnerStudentId}",
                student.StudentId, attemptId, attempt.StudentId);
            throw new ForbiddenException("Bạn không có quyền nộp bài cho lượt làm bài của học sinh khác.");
        }

        if (attempt.Status is AttemptStatuses.Submitted or AttemptStatuses.Graded or AttemptStatuses.Expired)
        {
            logger.LogInformation(
                "Idempotent submit: Attempt {AttemptId} already in {Status} state. Returning existing result.",
                attemptId, attempt.Status);
            return BuildResultDto(attempt);
        }

        if (attempt.Status != AttemptStatuses.InProgress)
        {
            throw new BadRequestException("Bài thi không ở trạng thái có thể nộp.", "INVALID_ATTEMPT_STATUS");
        }

        var expiresAt = ResolveExpiresAt(attempt, attempt.Assignment);
        if (DateTime.UtcNow > expiresAt)
        {
            var expiredOrSubmittedAttempt = await FinalizeTimedOutAttemptAsync(attempt, expiresAt, cancellationToken);
            return BuildResultDto(expiredOrSubmittedAttempt);
        }

        if (RequiresManualGrading(attempt.Assignment))
        {
            attempt.MarkAsSubmitted(DateTime.UtcNow);
            attempt.UpdatedAt = DateTime.UtcNow;
            assignmentRepository.UpdateAttempt(attempt);

            // Chấm trước các câu hỏi trắc nghiệm (MCQ) nếu có
            foreach (var q in attempt.Assignment.Questions)
            {
                var isMcq = string.Equals(q.QuestionType, "MCQ", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(q.QuestionType, "SINGLE_CHOICE", StringComparison.OrdinalIgnoreCase);
                if (isMcq)
                {
                    var studentAnswer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == q.QuestionId);
                    if (studentAnswer?.SelectedOptionId != null)
                    {
                        var correctOption = q.Options.FirstOrDefault(o => o.IsCorrect);
                        if (correctOption != null && correctOption.OptionId == studentAnswer.SelectedOptionId.Value)
                        {
                            studentAnswer.Score = q.Score;
                        }
                        else
                        {
                            studentAnswer.Score = 0m;
                        }
                    }
                    else if (studentAnswer != null)
                    {
                        studentAnswer.Score = 0m;
                    }
                }
            }

            // Gửi yêu cầu chấm AI cho các câu tự luận (ESSAY)
            var essayQuestions = attempt.Assignment.Questions
                .Where(q => string.Equals(q.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var essayQ in essayQuestions)
            {
                var studentAnswer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == essayQ.QuestionId);
                var answerText = studentAnswer?.AnswerText ?? string.Empty;

                var command = new EssayGradingAiCommand(
                    SchemaVersion: EssayGradingAiContract.SchemaVersion,
                    JobId: Guid.NewGuid(),
                    AttemptId: attempt.AttemptId,
                    StudentId: attempt.StudentId,
                    AssignmentId: attempt.AssignmentId,
                    QuestionId: essayQ.QuestionId,
                    QuestionText: essayQ.Content,
                    StudentAnswer: answerText,
                    MaxScore: essayQ.Score,
                    Rubric: null,
                    Subject: attempt.Assignment.Class?.Subject?.SubjectName,
                    Grade: null,
                    OccurredAt: DateTime.UtcNow);

                var outboxMessage = new OutboxMessage
                {
                    Id = Guid.NewGuid(),
                    EventType = "EssayGradingRequested",
                    AggregateId = attempt.AttemptId.ToString(),
                    Payload = EssayGradingAiContract.Serialize(command),
                    Status = OutboxMessageStatus.Pending,
                    CreatedAt = DateTime.UtcNow
                };

                await outboxRepository.AddAsync(outboxMessage, cancellationToken);
            }

            try
            {
                await EnqueueSubmissionNotificationAsync(attempt, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (TransactionConflictException) when (allowConcurrencyRetry)
            {
                unitOfWork.ClearTrackedChanges();
                return await SubmitAttemptCoreAsync(
                    attemptId,
                    allowConcurrencyRetry: false,
                    cancellationToken);
            }
            catch (TransactionConflictException)
            {
                throw new ConflictException("Lượt làm bài vừa thay đổi. Vui lòng thử nộp lại.", "SUBMIT_CONFLICT");
            }

            logger.LogInformation(
                "Attempt {AttemptId} submitted with {EssayCount} essay questions queued for AI grading. StudentId={StudentId}, ExamId={ExamId}",
                attempt.AttemptId,
                essayQuestions.Count,
                attempt.StudentId,
                attempt.AssignmentId);

            return BuildResultDto(attempt);
        }

        var gradingResult = gradingService.GradeAttempt(attempt);

        attempt.MarkAsGraded(gradingResult.Score, DateTime.UtcNow);
        attempt.UpdatedAt = DateTime.UtcNow;

        assignmentRepository.UpdateAttempt(attempt);
        try
        {
            await EnqueueSubmissionNotificationAsync(attempt, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (TransactionConflictException) when (allowConcurrencyRetry)
        {
            unitOfWork.ClearTrackedChanges();
            return await SubmitAttemptCoreAsync(
                attemptId,
                allowConcurrencyRetry: false,
                cancellationToken);
        }
        catch (TransactionConflictException)
        {
            throw new ConflictException("Lượt làm bài vừa thay đổi. Vui lòng thử nộp lại.", "SUBMIT_CONFLICT");
        }

        logger.LogInformation(
            "Attempt {AttemptId} submitted and graded: Score={Score}/{TotalScore}, Correct={Correct}/{Total}",
            attempt.AttemptId,
            attempt.Score,
            gradingResult.TotalScore,
            gradingResult.CorrectCount,
            gradingResult.TotalQuestions);

        return BuildResultDto(attempt, gradingService, gradingResult);
    }

    public async Task<StudentAttemptResultDto> GetAttemptResultAsync(
        Guid attemptId,
        CancellationToken cancellationToken = default)
    {
        var student = await RequireStudentAsync(cancellationToken);
        var attempt = await assignmentRepository.GetAttemptByIdAsync(
            attemptId,
            includeDetails: true,
            asNoTracking: false,
            cancellationToken);

        if (attempt is null || attempt.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy lượt làm bài thi.");
        }

        if (attempt.StudentId != student.StudentId)
        {
            throw new ForbiddenException("Bạn không có quyền xem kết quả của học sinh khác.");
        }

        if (attempt.Status == AttemptStatuses.InProgress)
        {
            var expiresAt = ResolveExpiresAt(attempt, attempt.Assignment);
            if (DateTime.UtcNow > expiresAt)
            {
                attempt = await FinalizeTimedOutAttemptAsync(attempt, expiresAt, cancellationToken);
                return BuildResultDto(attempt);
            }

            throw new BadRequestException("Bài thi chưa được nộp.", "ATTEMPT_NOT_SUBMITTED");
        }

        if (attempt.Status is not (AttemptStatuses.Submitted or AttemptStatuses.Graded or AttemptStatuses.Expired))
        {
            throw new BadRequestException("Lượt làm bài không có kết quả.", "INVALID_ATTEMPT_STATUS");
        }

        return BuildResultDto(attempt);
    }

    /// <summary>
    /// Builds result DTO from stored attempt data without calling GradingService.
    /// Used for idempotent returns and result viewing where re-grading is not desired.
    /// </summary>
    private static StudentAttemptResultDto BuildResultDto(AssignmentAttempt attempt)
    {
        var questions = attempt.Assignment.Questions.ToList();
        var submittedAt = attempt.SubmittedAt ?? attempt.UpdatedAt ?? DateTime.UtcNow;
        var durationSeconds = (int)Math.Max(0, (submittedAt - attempt.StartedAt).TotalSeconds);

        // Pending manual grading: do not leak scores or correct/wrong breakdowns.
        if (string.Equals(attempt.Status, AttemptStatuses.Submitted, StringComparison.Ordinal))
        {
            return new StudentAttemptResultDto(
                AttemptId: attempt.AttemptId,
                ExamId: attempt.AssignmentId,
                ExamTitle: attempt.Assignment.Title,
                Status: attempt.Status,
                Score: null,
                TotalScore: null,
                CorrectCount: null,
                WrongCount: null,
                UnansweredCount: null,
                TotalQuestions: questions.Count,
                StartedAt: attempt.StartedAt,
                SubmittedAt: attempt.SubmittedAt,
                DurationSeconds: null);
        }

        var answerMap = attempt.StudentAnswers.ToDictionary(a => a.QuestionId);
        var correctCount = 0;
        var wrongCount = 0;
        var unansweredCount = 0;

        foreach (var q in questions)
        {
            if (string.Equals(q.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
            {
                if (!answerMap.TryGetValue(q.QuestionId, out var essayAnswer) ||
                    string.IsNullOrWhiteSpace(essayAnswer.AnswerText))
                {
                    unansweredCount++;
                }

                continue;
            }

            if (answerMap.TryGetValue(q.QuestionId, out var ans) && ans.SelectedOptionId.HasValue)
            {
                if (q.Options.Any(option => option.IsCorrect && option.OptionId == ans.SelectedOptionId.Value))
                    correctCount++;
                else
                    wrongCount++;
            }
            else
            {
                unansweredCount++;
            }
        }

        return new StudentAttemptResultDto(
            AttemptId: attempt.AttemptId,
            ExamId: attempt.AssignmentId,
            ExamTitle: attempt.Assignment.Title,
            Status: attempt.Status,
            Score: attempt.Score ?? 0.0m,
            TotalScore: ResolveTotalScore(attempt.Assignment),
            CorrectCount: correctCount,
            WrongCount: wrongCount,
            UnansweredCount: unansweredCount,
            TotalQuestions: questions.Count,
            StartedAt: attempt.StartedAt,
            SubmittedAt: attempt.SubmittedAt,
            DurationSeconds: durationSeconds);
    }

    /// <summary>
    /// Builds result DTO by reusing GradingService for consistent counting logic.
    /// Accepts an optional pre-computed GradingResult to avoid redundant computation.
    /// </summary>
    private static StudentAttemptResultDto BuildResultDto(
        AssignmentAttempt attempt,
        IGradingService gradingService,
        GradingResult? precomputedResult = null)
    {
        if (string.Equals(attempt.Status, AttemptStatuses.Submitted, StringComparison.Ordinal))
        {
            return BuildResultDto(attempt);
        }

        var result = precomputedResult ?? gradingService.GradeAttempt(attempt);

        var submittedAt = attempt.SubmittedAt ?? attempt.UpdatedAt ?? DateTime.UtcNow;
        var durationSeconds = (int)Math.Max(0, (submittedAt - attempt.StartedAt).TotalSeconds);

        return new StudentAttemptResultDto(
            AttemptId: attempt.AttemptId,
            ExamId: attempt.AssignmentId,
            ExamTitle: attempt.Assignment.Title,
            Status: attempt.Status,
            Score: attempt.Score ?? 0.0m,
            TotalScore: result.TotalScore,
            CorrectCount: result.CorrectCount,
            WrongCount: result.WrongCount,
            UnansweredCount: result.UnansweredCount,
            TotalQuestions: result.TotalQuestions,
            StartedAt: attempt.StartedAt,
            SubmittedAt: attempt.SubmittedAt,
            DurationSeconds: durationSeconds);
    }

    private async Task<AssignmentAttempt> FinalizeTimedOutAttemptAsync(
        AssignmentAttempt attempt,
        DateTime expiresAt,
        CancellationToken cancellationToken,
        bool allowConcurrencyRetry = true)
    {
        if (attempt.Status != AttemptStatuses.InProgress)
        {
            return attempt;
        }

        if (RequiresManualGrading(attempt.Assignment))
        {
            attempt.MarkAsSubmitted(expiresAt);
            attempt.UpdatedAt = DateTime.UtcNow;
            assignmentRepository.UpdateAttempt(attempt);

            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return attempt;
            }
            catch (TransactionConflictException) when (allowConcurrencyRetry)
            {
                unitOfWork.ClearTrackedChanges();
                var reloaded = await assignmentRepository.GetAttemptByIdAsync(
                    attempt.AttemptId,
                    includeDetails: true,
                    asNoTracking: false,
                    cancellationToken);
                if (reloaded is null)
                {
                    throw;
                }

                return await FinalizeTimedOutAttemptAsync(
                    reloaded,
                    expiresAt,
                    cancellationToken,
                    allowConcurrencyRetry: false);
            }
        }

        return await ExpireAttemptAsync(attempt, expiresAt, cancellationToken, allowConcurrencyRetry);
    }

    private async Task<AssignmentAttempt> ExpireAttemptAsync(
        AssignmentAttempt attempt,
        DateTime expiresAt,
        CancellationToken cancellationToken,
        bool allowConcurrencyRetry = true)
    {
        if (attempt.Status != AttemptStatuses.InProgress)
        {
            return attempt;
        }

        var gradingResult = gradingService.GradeAttempt(attempt);
        attempt.MarkAsExpired(gradingResult.Score, expiresAt);
        attempt.UpdatedAt = DateTime.UtcNow;
        assignmentRepository.UpdateAttempt(attempt);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return attempt;
        }
        catch (TransactionConflictException) when (allowConcurrencyRetry)
        {
            unitOfWork.ClearTrackedChanges();
            var currentAttempt = await assignmentRepository.GetAttemptByIdAsync(
                attempt.AttemptId,
                includeDetails: true,
                asNoTracking: false,
                cancellationToken);
            if (currentAttempt is null)
            {
                throw new NotFoundException("Không tìm thấy lượt làm bài thi.");
            }

            if (currentAttempt.Status is AttemptStatuses.Submitted or AttemptStatuses.Graded or AttemptStatuses.Expired)
            {
                return currentAttempt;
            }

            return await ExpireAttemptAsync(
                currentAttempt,
                ResolveExpiresAt(currentAttempt, currentAttempt.Assignment),
                cancellationToken,
                allowConcurrencyRetry: false);
        }
        catch (TransactionConflictException)
        {
            throw new ConflictException(
                "Lượt làm bài vừa thay đổi trong khi hết giờ.",
                "ATTEMPT_EXPIRATION_CONFLICT");
        }
    }

    private static DateTime ResolveExpiresAt(AssignmentAttempt attempt, Assignment assignment)
    {
        if (attempt.ExpiresAt is { } persistedExpiresAt && persistedExpiresAt != default)
        {
            return persistedExpiresAt;
        }

        return ResolveExpiresAtFromStart(attempt.StartedAt, assignment);
    }

    private static DateTime ResolveExpiresAtFromStart(DateTime startedAt, Assignment assignment)
    {
        if (assignment.DurationMinutes is > 0)
        {
            return Min(startedAt.AddMinutes(assignment.DurationMinutes.Value), assignment.Deadline);
        }

        if (assignment.Deadline is { } deadline)
        {
            return deadline;
        }

        throw new BadRequestException(
            "Bài thi không có hạn làm bài hoặc thời lượng hợp lệ.",
            "INVALID_EXAM_DURATION");
    }

    private static bool RequiresManualGrading(Assignment assignment) =>
        assignment.Questions.Any(question =>
            string.Equals(question.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase));

    private static decimal ResolveTotalScore(Assignment assignment) =>
        assignment.TotalScore is > 0
            ? assignment.TotalScore.Value
            : assignment.Questions.Sum(question => Math.Max(question.Score, 0.0m));

    private static DateTime Min(DateTime durationExpiry, DateTime? assignmentDeadline)
        => assignmentDeadline is { } deadline && deadline < durationExpiry
            ? deadline
            : durationExpiry;

    private async Task<StudentProfile> RequireStudentAsync(CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        var student = await userRepository.GetStudentProfileByUserIdAsync(userId, cancellationToken);
        if (student?.User?.Role is { } studentRole && studentRole.RoleName != RoleNames.Student)
        {
            throw new ForbiddenException("Định danh hiện tại không có quyền học sinh.");
        }

        if (student is null)
        {
            var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken);
            if (user is null || user.Role?.RoleName != RoleNames.Student)
            {
                throw new ForbiddenException("Chỉ học sinh mới có quyền thực hiện chức năng này.");
            }

            throw new ForbiddenException("Không tìm thấy hồ sơ học sinh.");
        }

        return student;
    }

    private async Task EnqueueSubmissionNotificationAsync(
        AssignmentAttempt attempt,
        CancellationToken cancellationToken)
    {
        var teacherUserId = await classRepository.GetTeacherUserIdForClassAsync(
            attempt.Assignment.ClassId,
            cancellationToken);
        if (teacherUserId is not Guid resolvedTeacherUserId)
        {
            return;
        }

        await notificationOutboxWriter.EnqueueAsync(
            NotificationEvents.SubmissionSubmitted(
                attempt.AttemptId,
                attempt.Assignment.ClassId,
                attempt.Assignment.Title,
                resolvedTeacherUserId),
            cancellationToken);
    }
}
