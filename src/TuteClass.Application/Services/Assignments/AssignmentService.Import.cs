using FluentValidation;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Application.Services.Assignments.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.AiCredits;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    private const int MaxMetadataLength = 255;

    public async Task<ExamImportUploadResultDto> UploadExamImportAsync(
        UploadExamImportInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (uploadExamImportInputValidator ?? new UploadExamImportValidator()).ValidateAndThrowAppAsync(input, cancellationToken);
        // 1. Authorization: Only authenticated teachers can import exams
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        var teacherProfile = await userRepository.GetTeacherProfileByUserIdAsync(userId, cancellationToken);
        if (teacherProfile is null)
        {
            var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken);
            if (user is null || user.Role?.RoleName != RoleNames.Teacher)
            {
                throw new ForbiddenException("Chỉ giáo viên mới có quyền thực hiện chức năng nhập đề thi.");
            }

            throw new ForbiddenException("Không tìm thấy hồ sơ giáo viên.");
        }

        await subscriptionService.RequireAiAsync(teacherProfile.TeacherId, cancellationToken);

        // 2. Validate metadata fields
        if (string.IsNullOrWhiteSpace(input.ExamName))
        {
            throw new BadRequestException("Tên đề thi không được để trống.", "INVALID_EXAM_NAME");
        }

        var normalizedExamName = input.ExamName.Trim();
        if (normalizedExamName.Length > MaxMetadataLength)
        {
            throw new BadRequestException(
                $"Tên đề thi không được vượt quá {MaxMetadataLength} ký tự.",
                "INVALID_EXAM_NAME");
        }

        if (input.SubjectId == Guid.Empty)
        {
            throw new BadRequestException("Mã môn học không hợp lệ.", "INVALID_SUBJECT");
        }

        if (string.IsNullOrWhiteSpace(input.GradeId))
        {
            throw new BadRequestException("Khối lớp không được để trống.", "INVALID_GRADE");
        }

        var isGradeValid = ClassGradeLevels.IsValid(input.GradeId) || ClassGradeLevels.TryParse(input.GradeId, out _);
        if (!isGradeValid)
        {
            throw new BadRequestException("Khối lớp không hợp lệ.", "INVALID_GRADE");
        }

        if (input.SessionId == Guid.Empty)
        {
            throw new BadRequestException("Mã buổi học không hợp lệ.", "INVALID_SESSION");
        }

        // 3. Validate existence of entities in database
        var subject = await subjectRepository.GetByIdAsync(input.SubjectId, cancellationToken);
        if (subject is null || subject.IsDeleted ||
            !string.Equals(subject.Status, SubjectStatus.Active.ToString(), StringComparison.Ordinal))
        {
            throw new BadRequestException("Môn học không tồn tại hoặc đã bị xóa.", "INVALID_SUBJECT");
        }

        var session = await scheduleRepository.GetSessionWithDetailsAsync(input.SessionId, asNoTracking: true, cancellationToken);
        if (session is null || session.IsDeleted)
        {
            throw new BadRequestException("Buổi học không tồn tại hoặc đã bị xóa.", "INVALID_SESSION");
        }

        // 4. Domain permissions & consistency check
        if (session.Class is null || session.Class.TeacherId != teacherProfile.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền nhập đề thi cho buổi học của lớp này.");
        }

        if (session.Class.SubjectId != input.SubjectId)
        {
            throw new BadRequestException("Môn học không khớp với buổi học đã chọn.", "INVALID_SUBJECT");
        }

        ClassGradeLevels.TryParse(input.GradeId, out var parsedLevel);
        var inputGradeStorage = parsedLevel != default ? parsedLevel.ToStorageValue() : input.GradeId;
        if (!string.Equals(session.Class.GradeLevel, input.GradeId, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(session.Class.GradeLevel, inputGradeStorage, StringComparison.OrdinalIgnoreCase))
        {
            throw new BadRequestException("Khối lớp không khớp với buổi học đã chọn.", "INVALID_GRADE");
        }

        // 5. Validate file boundary, signature, and OOXML structure
        var safeFileName = NormalizeClientFileName(input.FileName);
        fileValidator.Validate(input.Content, safeFileName, input.ContentType, input.Length);

        if (input.TextbookSeriesId == Guid.Empty)
        {
            throw new BadRequestException("Phải chọn bộ sách trước khi gắn thẻ câu hỏi.", "INVALID_TEXTBOOK_SERIES");
        }

        if (curriculumCatalog is not null)
        {
            var series = await curriculumCatalog.ListSeriesAsync(input.SubjectId, inputGradeStorage, cancellationToken);
            if (!series.Any(item => item.TextbookSeriesId == input.TextbookSeriesId))
            {
                throw new BadRequestException("Bộ sách không thuộc môn và khối đã chọn.", "INVALID_TEXTBOOK_SERIES");
            }
        }

        var bucket = storageOptions.Value.BucketName;
        if (string.IsNullOrWhiteSpace(bucket))
        {
            throw new ServiceUnavailableException("Hệ thống lưu trữ tệp chưa được cấu hình.");
        }

        var outboxId = Guid.NewGuid();
        await using var creditHold = await HoldAiCreditsAsync(
            teacherProfile.TeacherId, AiFeatures.ExamImport, 0, outboxId, cancellationToken);

        var jobId = Guid.NewGuid();
        var objectKey = ExamImportStorageKeyHelper.BuildOriginalKey(jobId, safeFileName);
        var standardContentType = ResolveStandardContentType(safeFileName);

        // 6. Create ImportJob with initial status UPLOADING and persist in DB
        var job = new ExamImportJob
        {
            JobId = jobId,
            DocumentId = Guid.NewGuid(),
            TeacherId = teacherProfile.TeacherId,
            ExamName = normalizedExamName,
            SubjectId = input.SubjectId,
            GradeId = inputGradeStorage,
            SessionId = input.SessionId,
            TextbookSeriesId = input.TextbookSeriesId,
            OriginalFileName = safeFileName,
            Source = ExamImportSource.File,
            OriginalBucket = null,
            OriginalKey = null,
            PreviewBucket = null,
            PreviewKey = null,
            ResultBucket = null,
            ResultKey = null,
            ErrorCode = null,
            ErrorMessage = null,
            CompletedAt = null,
        };
        job.MarkAsUploading(bucket, objectKey);

        await examImportJobRepository.AddAsync(job, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // 7. Upload to Object Storage with deterministic key and standard Content-Type
        try
        {
            await objectStorageService.UploadAsync(
                input.Content,
                bucket,
                objectKey,
                standardContentType,
                cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Failed to upload original exam file to object storage: JobId={JobId}, Bucket={Bucket}, Key={Key}",
                job.JobId,
                bucket,
                objectKey);

            var cleanupSucceeded = await TryDeleteUploadedObjectAsync(job.JobId, bucket, objectKey);
            await TryMarkJobFailedAsync(
                job.JobId,
                ExamImportErrorSanitizer.StorageFailureCode,
                ExamImportErrorSanitizer.StorageFailureMessage,
                cleanupSucceeded ? null : bucket,
                cleanupSucceeded ? null : objectKey,
                clearOriginalReference: cleanupSucceeded);
            throw new ServiceUnavailableException(ExamImportErrorSanitizer.StorageFailureMessage);
        }

        // 8. Transactional Outbox: Update Job + Insert OutboxMessage in a single atomic transaction
        job.MarkAsQueued(bucket, objectKey);
        var aiCommand = ExamImportCommandMapper.ToAiCommand(
            job,
            outboxId,
            standardContentType,
            DateTime.UtcNow);
        var outboxMessage = new OutboxMessage
        {
            Id = outboxId,
            EventType = "ExamImportRequested",
            AggregateId = job.JobId.ToString(),
            Payload = ExamImportAiContract.Serialize(aiCommand),
            Status = OutboxMessageStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        try
        {
            await CommitReadyJobAndOutboxAsync(job, outboxMessage, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to finalize exam import job and outbox for JobId={JobId}", job.JobId);

            var transactionCommitted = await ReconcileFinalizationFailureAsync(job.JobId, bucket, objectKey);
            if (!transactionCommitted)
            {
                throw new ServiceUnavailableException("Không thể xếp hàng tệp đề thi để xử lý.");
            }
        }

        creditHold.Keep();
        logger.LogInformation(
            "Exam import job created, uploaded to S3, and queued in Outbox successfully: JobId={JobId}, Bucket={Bucket}, Key={Key}, OutboxId={OutboxId}",
            job.JobId,
            bucket,
            objectKey,
            outboxMessage.Id);

        return new ExamImportUploadResultDto(
            JobId: job.JobId,
            ExamName: job.ExamName,
            SubjectId: job.SubjectId,
            GradeId: job.GradeId,
            SessionId: job.SessionId,
            FileName: job.OriginalFileName,
            FileSizeBytes: input.Length,
            ContentType: standardContentType,
            Status: job.Status.ToApiValue(),
            Progress: job.Progress,
            OriginalBucket: job.OriginalBucket,
            OriginalKey: job.OriginalKey,
            Message: "Tệp đề thi đã được tải lên lưu trữ và tạo tiến trình xử lý thành công.");
    }

    public async Task<ExamImportJobStatusDto> GetJobStatusAsync(
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        // 1. Authorization
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        var teacherProfile = await userRepository.GetTeacherProfileByUserIdAsync(userId, cancellationToken);
        if (teacherProfile is null)
        {
            var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken);
            if (user is null || user.Role?.RoleName != RoleNames.Teacher)
            {
                throw new ForbiddenException("Chỉ giáo viên mới có quyền xem trạng thái tiến trình nhập đề thi.");
            }

            throw new ForbiddenException("Không tìm thấy hồ sơ giáo viên.");
        }

        // 2. Fetch Job
        var job = await examImportJobRepository.GetByIdAsync(jobId, asNoTracking: true, cancellationToken);
        if (job is null || job.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy tiến trình nhập đề thi.");
        }

        // 3. Ensure teacher owns the job
        if (job.TeacherId != teacherProfile.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền xem trạng thái của tiến trình này.");
        }

        // 4. Sanitize and build status DTO
        ExamImportJobErrorDto? errorDto = null;
        if (job.Status == ExamImportStatus.Failed && !string.IsNullOrWhiteSpace(job.ErrorCode))
        {
            errorDto = new ExamImportJobErrorDto(
                ExamImportErrorSanitizer.SanitizeCode(job.ErrorCode),
                MapSafeStatusError(job.ErrorCode));
        }

        var previewAvailable = !string.IsNullOrWhiteSpace(job.PreviewKey);

        var classId = await ResolveJobClassIdAsync(job, cancellationToken);

        return new ExamImportJobStatusDto(
            JobId: job.JobId,
            Status: job.Status.ToApiValue(),
            Progress: job.Progress,
            CurrentStage: job.CurrentStage,
            PreviewAvailable: previewAvailable,
            CompletedAt: job.CompletedAt,
            Error: errorDto,
            ClassId: classId);
    }

    // The publish step needs the class (its sessions, name, subject). Without it a teacher who
    // opens the job link directly (no ?classId=) could not pick a session nor publish.
    private async Task<Guid?> ResolveJobClassIdAsync(ExamImportJob job, CancellationToken cancellationToken)
    {
        if (job.SessionId == Guid.Empty)
        {
            return null;
        }

        var session = await scheduleRepository.GetSessionWithDetailsAsync(job.SessionId, asNoTracking: true, cancellationToken);
        return session?.ClassId;
    }

    public async Task<IReadOnlyList<ExamImportDraftListItemDto>> GetDraftsByClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        if (classId == Guid.Empty)
        {
            throw new BadRequestException("classId không hợp lệ.", "INVALID_CLASS_ID");
        }

        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser,
            userRepository,
            logger,
            cancellationToken);

        var classEntity = await classRepository.GetByIdAsync(classId, cancellationToken)
            ?? throw new NotFoundException("Class", classId);

        if (classEntity.TeacherId != teacher.TeacherId)
        {
            logger.LogWarning(
                "Teacher {TeacherId} attempted to list exam-import drafts for class {ClassId} owned by teacher {OwnerTeacherId}",
                teacher.TeacherId,
                classId,
                classEntity.TeacherId);
            throw new ForbiddenException("Bạn chỉ có thể xem bản nháp đề thi của lớp do mình quản lý.");
        }

        var jobs = await examImportJobRepository.GetDraftsByClassIdAsync(
            classId,
            teacher.TeacherId,
            cancellationToken);

        return jobs.Select(job => MapDraftListItem(job, classId)).ToList();
    }

    private static ExamImportDraftListItemDto MapDraftListItem(ExamImportJob job, Guid classId)
    {
        ExamImportDraftSessionDto? sessionDto = null;
        if (job.Session is not null && !job.Session.IsDeleted)
        {
            ExamImportDraftSessionLessonDto? lessonDto = null;
            if (job.Session.Lesson is not null && !job.Session.Lesson.IsDeleted)
            {
                lessonDto = new ExamImportDraftSessionLessonDto(
                    LessonId: job.Session.Lesson.LessonId,
                    LessonNumber: null,
                    Title: string.IsNullOrWhiteSpace(job.Session.Lesson.Title)
                        ? null
                        : job.Session.Lesson.Title);
            }

            sessionDto = new ExamImportDraftSessionDto(
                SessionId: job.Session.SessionId,
                StartDateTime: job.Session.StartDateTime,
                EndDateTime: job.Session.EndDateTime,
                Status: job.Session.Status,
                Lesson: lessonDto);
        }

        return new ExamImportDraftListItemDto(
            JobId: job.JobId,
            ClassId: classId,
            SessionId: job.SessionId,
            ExamName: job.ExamName,
            Status: job.Status.ToString(),
            CreatedAt: job.CreatedAt,
            Session: sessionDto);
    }

    private async Task CommitReadyJobAndOutboxAsync(
        ExamImportJob job,
        OutboxMessage outboxMessage,
        CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            examImportJobRepository.Update(job);
            await outboxRepository.AddAsync(outboxMessage, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception rollbackException)
            {
                logger.LogError(rollbackException, "Failed to roll back exam import finalization for JobId={JobId}", job.JobId);
            }

            throw;
        }
    }

    private async Task<bool> ReconcileFinalizationFailureAsync(Guid jobId, string bucket, string objectKey)
    {
        unitOfWork.ClearTrackedChanges();

        ExamImportJob? persistedJob;
        try
        {
            persistedJob = await examImportJobRepository.GetByIdAsync(
                jobId,
                asNoTracking: false,
                CancellationToken.None);
        }
        catch (Exception reconciliationException)
        {
            logger.LogCritical(
                reconciliationException,
                "Could not determine transaction outcome for JobId={JobId}; object cleanup was intentionally skipped.",
                jobId);
            return false;
        }

        if (persistedJob is not null &&
            persistedJob.Status == ExamImportStatus.Queued &&
            string.Equals(persistedJob.OriginalBucket, bucket, StringComparison.Ordinal) &&
            string.Equals(persistedJob.OriginalKey, objectKey, StringComparison.Ordinal))
        {
            logger.LogWarning("Recovered an ambiguous commit outcome for JobId={JobId}; job and outbox were committed.", jobId);
            return true;
        }

        var cleanupSucceeded = await TryDeleteUploadedObjectAsync(jobId, bucket, objectKey);

        await TryMarkJobFailedAsync(
            jobId,
            ExamImportErrorSanitizer.DispatchFailureCode,
            ExamImportErrorSanitizer.DispatchFailureMessage,
            cleanupSucceeded ? null : bucket,
            cleanupSucceeded ? null : objectKey,
            clearOriginalReference: cleanupSucceeded);
        return false;
    }

    private async Task<bool> TryDeleteUploadedObjectAsync(Guid jobId, string bucket, string objectKey)
    {
        try
        {
            // Delete is intentionally attempted even when PutObject threw: a timeout can mean the
            // server stored the object but the client never received the response.
            await objectStorageService.DeleteAsync(bucket, objectKey, CancellationToken.None);
            return true;
        }
        catch (Exception cleanupException)
        {
            logger.LogError(
                cleanupException,
                "Failed to compensate object storage for JobId={JobId}, Bucket={Bucket}, Key={Key}",
                jobId,
                bucket,
                objectKey);
            return false;
        }
    }

    private async Task TryMarkJobFailedAsync(
        Guid jobId,
        string errorCode,
        string safeMessage,
        string? possibleOrphanBucket = null,
        string? possibleOrphanKey = null,
        bool clearOriginalReference = false)
    {
        try
        {
            unitOfWork.ClearTrackedChanges();
            var persistedJob = await examImportJobRepository.GetByIdAsync(
                jobId,
                asNoTracking: false,
                CancellationToken.None);

            if (persistedJob is null ||
                persistedJob.Status is ExamImportStatus.Failed or ExamImportStatus.ReviewRequired or
                    ExamImportStatus.Verified or ExamImportStatus.Published)
            {
                return;
            }

            if (clearOriginalReference)
            {
                persistedJob.OriginalBucket = null;
                persistedJob.OriginalKey = null;
            }
            else if (!string.IsNullOrWhiteSpace(possibleOrphanBucket) &&
                !string.IsNullOrWhiteSpace(possibleOrphanKey))
            {
                // Retain a cleanup reference when compensation fails so the object is not orphaned
                // without any durable identifier. FAILED jobs are never dispatched to AI.
                persistedJob.OriginalBucket = possibleOrphanBucket;
                persistedJob.OriginalKey = possibleOrphanKey;
            }

            persistedJob.MarkAsFailed(errorCode, safeMessage);
            examImportJobRepository.Update(persistedJob);
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception persistenceException)
        {
            logger.LogCritical(
                persistenceException,
                "Failed to persist safe failure state for JobId={JobId}, ErrorCode={ErrorCode}",
                jobId,
                errorCode);
        }
    }

    private static string NormalizeClientFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new BadRequestException("Tên tệp không hợp lệ.", "INVALID_EXAM_FILE_NAME");
        }

        var normalizedSeparators = fileName.Replace('\\', '/');
        var safeName = normalizedSeparators[(normalizedSeparators.LastIndexOf('/') + 1)..].Trim();
        if (string.IsNullOrWhiteSpace(safeName) ||
            safeName.Length > MaxMetadataLength ||
            safeName.Any(char.IsControl))
        {
            throw new BadRequestException(
                $"Tên tệp không hợp lệ hoặc vượt quá {MaxMetadataLength} ký tự.",
                "INVALID_EXAM_FILE_NAME");
        }

        return safeName;
    }

    private static string MapSafeStatusError(string? errorCode)
        => errorCode switch
        {
            ExamImportErrorSanitizer.StorageFailureCode => ExamImportErrorSanitizer.StorageFailureMessage,
            ExamImportErrorSanitizer.DispatchFailureCode => ExamImportErrorSanitizer.DispatchFailureMessage,
            _ => ExamImportErrorSanitizer.AiFailureMessage
        };

    private static string ResolveStandardContentType(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        if (string.Equals(ext, ".docx", StringComparison.OrdinalIgnoreCase))
        {
            return "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
        }

        if (string.Equals(ext, ".pptx", StringComparison.OrdinalIgnoreCase))
        {
            return "application/vnd.openxmlformats-officedocument.presentationml.presentation";
        }

        if (string.Equals(ext, ".doc", StringComparison.OrdinalIgnoreCase))
        {
            return "application/msword";
        }

        if (string.Equals(ext, ".wpd", StringComparison.OrdinalIgnoreCase))
        {
            return "application/vnd.wordperfect";
        }

        if (string.Equals(ext, ".odt", StringComparison.OrdinalIgnoreCase))
        {
            return "application/vnd.oasis.opendocument.text";
        }

        return "application/pdf";
    }

    public async Task<ExamImportSaveDraftResultDto> SaveExamImportDraftAsync(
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
                "Teacher {TeacherId} attempted to save draft for job {JobId} owned by teacher {OwnerTeacherId}",
                teacher.TeacherId, jobId, job.TeacherId);
            throw new ForbiddenException("Bạn không có quyền lưu bản nháp đề thi này.");
        }

        if (job.Status != ExamImportStatus.ReviewRequired && job.Status != ExamImportStatus.Verified)
        {
            throw new BadRequestException($"Không thể lưu bản nháp của đề thi ở trạng thái '{job.Status}'. Chỉ hỗ trợ trạng thái 'ReviewRequired' hoặc 'Verified'.", "INVALID_STATE");
        }

        var session = await scheduleRepository.GetSessionWithDetailsAsync(
            job.SessionId,
            asNoTracking: true,
            cancellationToken);

        if (session is null || session.IsDeleted)
        {
            throw new BadRequestException("Buổi học gốc của đề thi không tồn tại.", "SESSION_NOT_FOUND");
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

        Assignment assignment;
        bool isNewAssignment = false;

        if (job.AssignmentId.HasValue && job.AssignmentId.Value != Guid.Empty)
        {
            var existing = await assignmentRepository.GetAssignmentByIdAsync(
                job.AssignmentId.Value,
                includeQuestions: true,
                asNoTracking: false,
                cancellationToken);

            if (existing is not null)
            {
                ValidateLinkedDraft(existing, teacher.TeacherId);
                assignment = existing;
            }
            else
            {
                throw new ConflictException("Không tìm thấy bản nháp liên kết.", "DRAFT_LINK_INVALID");
            }
        }
        else
        {
            var reusableDraft = await FindReusableImportDraftAsync(
                teacher.TeacherId,
                mergedQuestions.Select(question => question.QuestionId),
                cancellationToken);
            if (reusableDraft is not null)
            {
                ValidateLinkedDraft(reusableDraft, teacher.TeacherId);
                assignment = reusableDraft;
                job.AssignmentId = assignment.AssignmentId;
            }
            else
            {
                isNewAssignment = true;
                assignment = CreateDraftAssignment(job, session, teacher.TeacherId);
                job.AssignmentId = assignment.AssignmentId;
            }
        }

        var takenQuestionIds = isNewAssignment
            ? await LoadTakenQuestionIdsAsync(mergedQuestions.Select(question => question.QuestionId), cancellationToken)
            : new HashSet<Guid>();

        assignment.Title = job.ExamName;
        assignment.TotalScore = mergedQuestions.Sum(q => q.Score);
        assignment.Status = AssignmentStatuses.Draft;

        var questionItems = new List<ExamImportSaveDraftQuestionItemDto>();

        var activeSourceIds = mergedQuestions.Select(q => q.QuestionId).ToHashSet();
        foreach (var removed in assignment.Questions.Where(q => !activeSourceIds.Contains(q.QuestionId)))
            removed.IsDeleted = true;

        foreach (var mq in mergedQuestions)
        {
            var existingQuestion = assignment.Questions.FirstOrDefault(q => q.QuestionId == mq.QuestionId);
            Guid canonicalQuestionId;

            if (existingQuestion is not null)
            {
                canonicalQuestionId = existingQuestion.QuestionId;
                existingQuestion.IsDeleted = false;
                existingQuestion.Content = mq.Content;
                existingQuestion.Score = mq.Score;
                existingQuestion.OrderIndex = mq.OrderIndex;
                existingQuestion.QuestionType = mq.QuestionType;

                if (ImportRubricSync.ShouldReplaceRubric(existingQuestion, corrections.FirstOrDefault(c => c.QuestionId == mq.QuestionId), mq.Rubric))
                {
                    existingQuestion.Rubric = mq.Rubric;
                }

                QuestionTagFields.ApplyOfficial(existingQuestion, mq);

                if (AssignmentQuestionTypes.StoresOptions(mq.QuestionType))
                {
                    var choiceOptionIds = mq.Choices.Select(c => c.OptionId).Where(id => id != Guid.Empty).ToHashSet();
                    var optionsToRemove = existingQuestion.Options.Where(o => !choiceOptionIds.Contains(o.OptionId)).ToList();
                    foreach (var optToRemove in optionsToRemove)
                    {
                        optToRemove.IsDeleted = true;
                    }

                    foreach (var opt in mq.Choices)
                    {
                        var existingOpt = existingQuestion.Options.FirstOrDefault(o => o.OptionId == opt.OptionId);

                        if (existingOpt is not null)
                        {
                            existingOpt.Content = opt.Content;
                            existingOpt.IsDeleted = false;
                            existingOpt.IsCorrect = opt.IsCorrect;
                            existingOpt.OrderIndex = opt.OrderIndex;
                        }
                        else
                        {
                            assignmentRepository.AddQuestionOption(new AssignmentQuestionOption
                            {
                                OptionId = opt.OptionId != Guid.Empty ? opt.OptionId : Guid.NewGuid(),
                                QuestionId = canonicalQuestionId,
                                Content = opt.Content,
                                IsCorrect = opt.IsCorrect,
                                OrderIndex = opt.OrderIndex,
                            });
                        }
                    }
                }
                else
                {
                    // Non-MCQ question (ESSAY/etc): clear options
                    foreach (var option in existingQuestion.Options) option.IsDeleted = true;
                }
            }
            else
            {
                canonicalQuestionId = AllocateQuestionId(mq.QuestionId, takenQuestionIds);
                var keepSourceOptionIds = canonicalQuestionId == mq.QuestionId;
                var newQuestion = new AssignmentQuestion
                {
                    QuestionId = canonicalQuestionId,
                    AssignmentId = assignment.AssignmentId,
                    QuestionType = mq.QuestionType,
                    Content = mq.Content,
                    Score = mq.Score,
                    OrderIndex = mq.OrderIndex,
                    Rubric = mq.Rubric,
                };
                QuestionTagFields.ApplyOfficial(newQuestion, mq);

                if (AssignmentQuestionTypes.StoresOptions(mq.QuestionType))
                {
                    foreach (var opt in mq.Choices)
                    {
                        newQuestion.Options.Add(new AssignmentQuestionOption
                        {
                            OptionId = keepSourceOptionIds && opt.OptionId != Guid.Empty ? opt.OptionId : Guid.NewGuid(),
                            QuestionId = canonicalQuestionId,
                            Content = opt.Content,
                            IsCorrect = opt.IsCorrect,
                            OrderIndex = opt.OrderIndex,
                        });
                    }
                }

                assignment.Questions.Add(newQuestion);
            }

            questionItems.Add(new ExamImportSaveDraftQuestionItemDto(
                SourceQuestionId: mq.QuestionId,
                QuestionId: canonicalQuestionId,
                OrderIndex: mq.OrderIndex,
                ContentVersion: 1));
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            if (isNewAssignment)
            {
                await assignmentRepository.AddAssignmentAsync(assignment, cancellationToken);
            }
            examImportJobRepository.Update(job);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            logger.LogError(ex, "Failed to save draft exam import for JobId={JobId}", jobId);
            throw;
        }

        return new ExamImportSaveDraftResultDto(
            JobId: job.JobId,
            AssignmentId: assignment.AssignmentId,
            Status: "Draft",
            SavedAt: DateTime.UtcNow,
            Questions: questionItems);
    }

    private Assignment CreateDraftAssignment(ExamImportJob job, ClassSession session, Guid teacherId)
    {
        return new Assignment
        {
            AssignmentId = Guid.NewGuid(),
            ClassId = session.ClassId,
            SessionId = job.SessionId,
            LessonId = session.Lesson?.LessonId,
            Title = job.ExamName,
            Description = "Đề thi bản nháp",
            IsExam = true,
            AssignmentType = "Exam",
            AllowLateSubmission = false,
            AIGenerated = true,
            Status = AssignmentStatuses.Draft,
            CreatedByTeacherId = teacherId,
        };
    }
}
