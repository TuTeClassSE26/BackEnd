using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Assignments;

using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    private static readonly TimeSpan MaxSessionLookahead = TimeSpan.FromDays(180);

    public async Task<PublishedExamResultDto> PublishExamAsync(
        Guid jobId,
        PublishExamInput input,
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
                "Teacher {TeacherId} attempted to publish job {JobId} owned by teacher {OwnerTeacherId}",
                teacher.TeacherId, jobId, job.TeacherId);
            throw new ForbiddenException("Bạn không có quyền phát hành đề thi này.");
        }

        // Idempotency: Double publish returns existing published assignment (ignore new settings).
        if (job.Status == ExamImportStatus.Published && job.AssignmentId.HasValue)
        {
            var existingAssignment = await assignmentRepository.GetAssignmentByIdAsync(
                job.AssignmentId.Value,
                includeQuestions: true,
                asNoTracking: true,
                cancellationToken);

            if (existingAssignment is not null)
            {
                logger.LogInformation(
                    "Idempotent publish: JobId={JobId} already published as AssignmentId={AssignmentId}",
                    jobId, job.AssignmentId.Value);

                return ToPublishedResult(job, existingAssignment);
            }
        }

        if (job.Status != ExamImportStatus.Verified)
        {
            throw new BadRequestException(
                $"Chỉ có thể phát hành đề thi khi ở trạng thái 'Verified'. Trạng thái hiện tại: '{job.Status}'.",
                "INVALID_STATE_TRANSITION");
        }

        ValidatePublicationSettings(input);
        var examName = ResolveExamName(input.ExamName, job.ExamName);
        job.ExamName = examName;

        var originalSession = await scheduleRepository.GetSessionWithDetailsAsync(
            job.SessionId,
            asNoTracking: true,
            cancellationToken);
        if (originalSession is null || originalSession.IsDeleted)
        {
            throw new BadRequestException(
                "Buổi học gốc của đề thi không tồn tại.",
                "SESSION_NOT_FOUND");
        }

        var selectedSession = await scheduleRepository.GetSessionWithDetailsAsync(
            input.SessionId,
            asNoTracking: true,
            cancellationToken);
        ValidateSelectedSession(selectedSession, originalSession, teacher.TeacherId);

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

        var assignmentId = Guid.NewGuid();
        var deadlineUtc = NormalizeUtc(input.Deadline);

        // Only set FKs — do not attach Class/Teacher navigations. Those entities may already
        // be tracked (teacher auth / session load) and AddAssignmentAsync would identity-conflict.
        var assignment = new Assignment
        {
            AssignmentId = assignmentId,
            ClassId = selectedSession!.ClassId,
            SessionId = input.SessionId,
            LessonId = selectedSession.Lesson?.LessonId,
            Title = examName,
            Description = "Đề thi chính thức",
            IsExam = true,
            AssignmentType = "Exam",
            AllowLateSubmission = false,
            AIGenerated = true,
            Deadline = deadlineUtc,
            DurationMinutes = input.DurationMinutes,
            TotalScore = ExamImportScoreRules.RequiredTotalScore,
            CreatedByTeacherId = teacher.TeacherId,
            Status = AssignmentStatuses.Published,
            CreatedAt = DateTime.UtcNow,
            CreatedByUserId = currentUser.UserId
        };

        foreach (var mq in mergedQuestions)
        {
            var question = new AssignmentQuestion
            {
                QuestionId = Guid.NewGuid(),
                AssignmentId = assignmentId,
                QuestionType = mq.QuestionType,
                Content = mq.Content,
                Score = mq.Score,
                OrderIndex = mq.OrderIndex,
                Rubric = mq.Rubric,
                CreatedAt = DateTime.UtcNow
            };

            foreach (var opt in mq.Choices)
            {
                if (!string.Equals(mq.QuestionType, "MCQ", StringComparison.Ordinal))
                {
                    break;
                }

                var questionOption = new AssignmentQuestionOption
                {
                    OptionId = Guid.NewGuid(),
                    QuestionId = question.QuestionId,
                    Content = opt.Content,
                    IsCorrect = opt.IsCorrect,
                    OrderIndex = opt.OrderIndex,
                    CreatedAt = DateTime.UtcNow
                };
                question.Options.Add(questionOption);
            }

            assignment.Questions.Add(question);
        }

        job.AssignmentId = assignmentId;
        job.MarkAsPublished();

        var studentUserIds = await classRepository.GetActiveStudentUserIdsForClassAsync(
            assignment.ClassId,
            cancellationToken) ?? [];
        await notificationOutboxWriter.EnqueueAsync(
            NotificationEvents.AssignmentPublished(
                assignment.AssignmentId,
                assignment.ClassId,
                assignment.Title,
                selectedSession.StartDateTime,
                selectedSession.EndDateTime,
                deadlineUtc,
                studentUserIds),
            cancellationToken);

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            await assignmentRepository.AddAssignmentAsync(assignment, cancellationToken);
            examImportJobRepository.Update(job);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (TransactionConflictException ex)
        {
            logger.LogWarning(ex, "Concurrent publish detected for JobId={JobId}", job.JobId);
            await transaction.RollbackAsync(CancellationToken.None);
            unitOfWork.ClearTrackedChanges();

            var currentJob = await examImportJobRepository.GetByIdAsync(
                jobId,
                asNoTracking: true,
                cancellationToken);
            if (currentJob is { Status: ExamImportStatus.Published, AssignmentId: not null })
            {
                var publishedAssignment = await assignmentRepository.GetAssignmentByIdAsync(
                    currentJob.AssignmentId.Value,
                    includeQuestions: true,
                    asNoTracking: true,
                    cancellationToken);
                if (publishedAssignment is not null)
                {
                    return ToPublishedResult(currentJob, publishedAssignment);
                }
            }

            throw new ConflictException(
                "Trạng thái phát hành vừa thay đổi. Vui lòng thử lại.",
                "PUBLISH_CONFLICT");
        }
        catch (ConflictException ex) when (ex.Code == "IMPORT_ALREADY_PUBLISHED")
        {
            logger.LogWarning(ex, "Concurrent published-assignment conflict for JobId={JobId}", job.JobId);
            await transaction.RollbackAsync(CancellationToken.None);
            unitOfWork.ClearTrackedChanges();

            var currentJob = await examImportJobRepository.GetByIdAsync(
                jobId,
                asNoTracking: true,
                cancellationToken);
            if (currentJob is { Status: ExamImportStatus.Published, AssignmentId: not null })
            {
                var publishedAssignment = await assignmentRepository.GetAssignmentByIdAsync(
                    currentJob.AssignmentId.Value,
                    includeQuestions: true,
                    asNoTracking: true,
                    cancellationToken);
                if (publishedAssignment is not null)
                {
                    return ToPublishedResult(currentJob, publishedAssignment);
                }
            }

            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to publish exam for JobId={JobId}", job.JobId);
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }

        logger.LogInformation(
            "Exam published: JobId={JobId}, AssignmentId={AssignmentId}, ClassId={ClassId}, SessionId={SessionId}, Deadline={Deadline}, DurationMinutes={DurationMinutes}, QuestionCount={QuestionCount}, TotalScore={TotalScore}, TeacherId={TeacherId}",
            job.JobId,
            assignmentId,
            selectedSession.ClassId,
            input.SessionId,
            deadlineUtc,
            input.DurationMinutes,
            assignment.Questions.Count,
            ExamImportScoreRules.RequiredTotalScore,
            teacher.TeacherId);

        // Sync all official rubrics of essay questions to AI Service Knowledge Base (pgvector RAG)
        foreach (var q in assignment.Questions.Where(q => !string.IsNullOrWhiteSpace(q.Rubric)))
        {
            object? rubricObj = null;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(q.Rubric!);
                rubricObj = doc.RootElement.Clone();
            }
            catch
            {
                rubricObj = q.Rubric;
            }

            try
            {
                await essayGradingAiClient.IngestOfficialRubricAsync(
                    new IngestOfficialRubricAiRequest(
                        QuestionId: q.QuestionId.ToString(),
                        RawProblem: q.Content ?? assignment.Title ?? string.Empty,
                        IsOfficial: true,
                        Subject: job.Subject?.SubjectName,
                        Grade: int.TryParse(job.GradeId?.Replace("grade_", ""), out var g) ? g : null,
                        Rubric: rubricObj),
                    CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to ingest official rubric to AI Service for QuestionId={QuestionId}", q.QuestionId);
            }
        }

        return ToPublishedResult(job, assignment);
    }


    private static void ValidatePublicationSettings(PublishExamInput input)
    {
        if (input.SessionId == Guid.Empty)
        {
            throw new BadRequestException("Buổi học không hợp lệ.", "INVALID_SESSION");
        }

        var deadlineUtc = NormalizeUtc(input.Deadline);
        if (deadlineUtc <= DateTime.UtcNow)
        {
            throw new BadRequestException(
                "Hạn làm bài phải ở thời điểm tương lai.",
                "INVALID_DEADLINE");
        }

        if (input.DurationMinutes is <= 0)
        {
            throw new BadRequestException(
                "Thời lượng làm bài phải là số nguyên dương hoặc để trống (không giới hạn).",
                "INVALID_DURATION");
        }
    }

    private static string ResolveExamName(string? requestedName, string currentName)
    {
        var examName = string.IsNullOrWhiteSpace(requestedName) ? currentName : requestedName.Trim();
        if (string.IsNullOrWhiteSpace(examName) || examName.Length > 255)
        {
            throw new BadRequestException(
                "Tên đề thi không được để trống hoặc vượt quá 255 ký tự.",
                "INVALID_EXAM_NAME");
        }

        return examName;
    }

    private static void ValidateSelectedSession(
        ClassSession? selectedSession,
        ClassSession originalSession,
        Guid teacherId)
    {
        if (selectedSession is null || selectedSession.IsDeleted)
        {
            throw new BadRequestException("Buổi học không tồn tại.", "SESSION_NOT_FOUND");
        }

        if (!string.Equals(
                selectedSession.Status,
                SessionStatus.Scheduled.ToString(),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ConflictException(
                "Buổi học không còn ở trạng thái Scheduled.",
                "SESSION_NOT_AVAILABLE");
        }

        var startUtc = NormalizeUtc(selectedSession.StartDateTime);
        if (startUtc <= DateTime.UtcNow)
        {
            throw new ConflictException(
                "Buổi học đã qua thời gian bắt đầu.",
                "SESSION_NOT_AVAILABLE");
        }

        if (startUtc > DateTime.UtcNow.Add(MaxSessionLookahead))
        {
            throw new BadRequestException(
                "Chỉ được chọn buổi học trong vòng 180 ngày tới.",
                "INVALID_SESSION");
        }

        if (selectedSession.ClassId != originalSession.ClassId)
        {
            throw new BadRequestException(
                "Buổi học phải thuộc cùng lớp với đề thi đã nhập.",
                "SESSION_CLASS_MISMATCH");
        }

        if (selectedSession.Class is null || selectedSession.Class.TeacherId != teacherId)
        {
            throw new ForbiddenException("Bạn không có quyền phát hành đề thi cho lớp của giáo viên khác.");
        }
    }

    private static DateTime NormalizeUtc(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

    private static PublishedExamResultDto ToPublishedResult(
        TuteClass.Domain.Entities.Assignments.ExamImportJob job,
        Assignment assignment) => new(
        JobId: job.JobId,
        ExamId: assignment.AssignmentId,
        ExamName: assignment.Title,
        ClassId: assignment.ClassId,
        SessionId: assignment.SessionId ?? job.SessionId,
        Deadline: assignment.Deadline ?? DateTime.UtcNow,
        DurationMinutes: assignment.DurationMinutes,
        QuestionCount: assignment.Questions.Count,
        TotalScore: assignment.TotalScore ?? assignment.Questions.Sum(question => question.Score),
        Status: assignment.Status,
        PublishedAt: assignment.CreatedAt);
}
