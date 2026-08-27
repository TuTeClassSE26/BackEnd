using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.ExamImports.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.ExamImports;

public sealed class ExamPublishService(
    ICurrentUser currentUser,
    IUserRepository userRepository,
    IScheduleRepository scheduleRepository,
    IExamImportJobRepository examImportJobRepository,
    IAssignmentRepository assignmentRepository,
    IUnitOfWork unitOfWork,
    IObjectStorageService objectStorageService,
    IOptions<ObjectStorageOptions> storageOptions,
    ILogger<ExamPublishService> logger) : IExamPublishService
{
    public async Task<PublishedExamResultDto> PublishExamAsync(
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
                "Teacher {TeacherId} attempted to publish job {JobId} owned by teacher {OwnerTeacherId}",
                teacher.TeacherId, jobId, job.TeacherId);
            throw new ForbiddenException("Bạn không có quyền phát hành đề thi này.");
        }

        // Idempotency: Double publish returns existing published assignment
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

                return new PublishedExamResultDto(
                    JobId: job.JobId,
                    ExamId: existingAssignment.AssignmentId,
                    ExamName: existingAssignment.Title,
                    ClassId: existingAssignment.ClassId,
                    SessionId: job.SessionId,
                    QuestionCount: existingAssignment.Questions.Count,
                    TotalScore: existingAssignment.TotalScore ?? 10.0m,
                    Status: existingAssignment.Status,
                    PublishedAt: existingAssignment.CreatedAt);
            }
        }

        if (job.Status != ExamImportStatus.Verified)
        {
            throw new BadRequestException(
                $"Chỉ có thể phát hành đề thi khi ở trạng thái 'Verified'. Trạng thái hiện tại: '{job.Status}'.",
                "INVALID_STATE_TRANSITION");
        }

        var session = await scheduleRepository.GetSessionWithDetailsAsync(job.SessionId, asNoTracking: true, cancellationToken);
        if (session is null || session.IsDeleted)
        {
            throw new BadRequestException("Buổi học liên kết với đề thi không tồn tại.", "SESSION_NOT_FOUND");
        }

        if (session.Class is null || session.Class.TeacherId != teacher.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền phát hành đề thi cho lớp của giáo viên khác.");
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

        var assignmentId = Guid.NewGuid();
        var totalScore = mergedQuestions.Sum(q => q.Score);

        var assignment = new Assignment
        {
            AssignmentId = assignmentId,
            ClassId = session.ClassId,
            Class = session.Class,
            SessionId = job.SessionId,
            LessonId = session.Lesson?.LessonId,
            Title = job.ExamName,
            Description = "Đề thi chính thức",
            IsExam = true,
            AssignmentType = "Exam",
            AllowLateSubmission = false,
            AIGenerated = true,
            Deadline = session.EndDateTime,
            DurationMinutes = parsedResult.DurationMinutes ?? 45,
            TotalScore = totalScore,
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
                CreatedAt = DateTime.UtcNow
            };

            foreach (var opt in mq.Choices)
            {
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
            "Exam published: JobId={JobId}, AssignmentId={AssignmentId}, ClassId={ClassId}, QuestionCount={QuestionCount}, TotalScore={TotalScore}, TeacherId={TeacherId}",
            job.JobId, assignmentId, session.ClassId,
            assignment.Questions.Count, totalScore, teacher.TeacherId);

        return new PublishedExamResultDto(
            JobId: job.JobId,
            ExamId: assignment.AssignmentId,
            ExamName: assignment.Title,
            ClassId: assignment.ClassId,
            SessionId: job.SessionId,
            QuestionCount: assignment.Questions.Count,
            TotalScore: assignment.TotalScore ?? totalScore,
            Status: assignment.Status,
            PublishedAt: assignment.CreatedAt);
    }

    private static PublishedExamResultDto ToPublishedResult(
        TuteClass.Domain.Entities.ExamImports.ExamImportJob job,
        Assignment assignment) => new(
        JobId: job.JobId,
        ExamId: assignment.AssignmentId,
        ExamName: assignment.Title,
        ClassId: assignment.ClassId,
        SessionId: job.SessionId,
        QuestionCount: assignment.Questions.Count,
        TotalScore: assignment.TotalScore ?? assignment.Questions.Sum(question => question.Score),
        Status: assignment.Status,
        PublishedAt: assignment.CreatedAt);
}
