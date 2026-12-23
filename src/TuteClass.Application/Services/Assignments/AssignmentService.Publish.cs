using FluentValidation;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Application.Services.Assignments.Models;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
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

            if (existingAssignment is { IsDeleted: false, Status: AssignmentStatuses.Published }
                && existingAssignment.CreatedByTeacherId == teacher.TeacherId)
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

        if (stemVisualService is not null)
            await stemVisualService.ValidatePublishExpectationAsync(jobId, input.ExpectedReviewVersion, input.ExpectedQuestions, cancellationToken);

        // A replay returns the original settings; validate new input only for a new publication.
        await (publishExamInputValidator ?? new PublishExamValidator()).ValidateAndThrowAppAsync(input, cancellationToken);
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

        var deadlineUtc = NormalizeUtc(input.Deadline);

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
                if (existing.Questions.Count(q => !q.IsDeleted) != mergedQuestions.Count
                    || mergedQuestions.Any(mq => !existing.Questions.Any(q => !q.IsDeleted
                        && q.QuestionId == mq.QuestionId && q.Content == mq.Content
                        && q.Score == mq.Score && q.QuestionType == mq.QuestionType
                        && q.OrderIndex == mq.OrderIndex
                        && q.Options.Count(o => !o.IsDeleted) == mq.Choices.Count
                        && mq.Choices.All(choice => q.Options.Any(o => !o.IsDeleted
                            && o.OptionId == choice.OptionId && o.Content == choice.Content
                            && o.IsCorrect == choice.IsCorrect && o.OrderIndex == choice.OrderIndex)))))
                    throw new ConflictException("Đề đã thay đổi. Vui lòng lưu bản nháp trước khi phát hành.", "DRAFT_REQUIRES_SAVE");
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
            }
            else
            {
                isNewAssignment = true;
                assignment = new Assignment
                {
                    AssignmentId = Guid.NewGuid(),
                    CreatedByTeacherId = teacher.TeacherId,
                };
            }
        }

        var takenQuestionIds = isNewAssignment
            ? await LoadTakenQuestionIdsAsync(mergedQuestions.Select(question => question.QuestionId), cancellationToken)
            : new HashSet<Guid>();

        assignment.ClassId = selectedSession!.ClassId;
        assignment.SessionId = input.SessionId;
        assignment.LessonId = selectedSession.Lesson?.LessonId;
        assignment.Title = examName;
        assignment.Description = "Đề thi chính thức";
        assignment.IsExam = true;
        assignment.AssignmentType = "Exam";
        assignment.AllowLateSubmission = false;
        assignment.AIGenerated = true;
        assignment.Deadline = deadlineUtc;
        assignment.DurationMinutes = input.DurationMinutes;
        assignment.TotalScore = ExamImportScoreRules.RequiredTotalScore;

        var mergedQuestionIds = mergedQuestions.Select(mq => mq.QuestionId).Where(id => id != Guid.Empty).ToHashSet();
        var questionsToRemove = assignment.Questions.Where(q => !mergedQuestionIds.Contains(q.QuestionId)).ToList();
        foreach (var qToRemove in questionsToRemove)
        {
            qToRemove.IsDeleted = true;
        }

        foreach (var mq in mergedQuestions)
        {
            var existingQuestion = assignment.Questions.FirstOrDefault(q => q.QuestionId == mq.QuestionId);
            Guid canonicalQuestionId;

            if (existingQuestion is not null)
            {
                canonicalQuestionId = existingQuestion.QuestionId;
                existingQuestion.IsDeleted = false;
                existingQuestion.QuestionType = mq.QuestionType;
                existingQuestion.Content = mq.Content;
                existingQuestion.Score = mq.Score;
                existingQuestion.OrderIndex = mq.OrderIndex;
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
        }

        job.AssignmentId = assignment.AssignmentId;

        await EnqueueOfficialRubricIngestAsync(
            assignment,
            job.Subject?.SubjectName,
            job.GradeId,
            cancellationToken);

        assignment.Status = AssignmentStatuses.Published;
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
            if (stemVisualService is not null)
            {
                await stemVisualService.ValidatePublishExpectationAsync(jobId, input.ExpectedReviewVersion, input.ExpectedQuestions, cancellationToken);
                await stemVisualService.ValidateAndPinPublicationAsync(job, assignment, cancellationToken);
            }
            if (isNewAssignment)
            {
                await assignmentRepository.AddAssignmentAsync(assignment, cancellationToken);
            }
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
                if (publishedAssignment is { IsDeleted: false, Status: AssignmentStatuses.Published }
                    && publishedAssignment.CreatedByTeacherId == teacher.TeacherId)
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
                if (publishedAssignment is { IsDeleted: false, Status: AssignmentStatuses.Published }
                    && publishedAssignment.CreatedByTeacherId == teacher.TeacherId)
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
            assignment.AssignmentId,
            selectedSession.ClassId,
            input.SessionId,
            deadlineUtc,
            input.DurationMinutes,
            assignment.Questions.Count,
            ExamImportScoreRules.RequiredTotalScore,
            teacher.TeacherId);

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
        QuestionCount: assignment.Questions.Count(q => !q.IsDeleted),
        TotalScore: assignment.TotalScore ?? assignment.Questions.Sum(question => question.Score),
        Status: assignment.Status,
        PublishedAt: assignment.CreatedAt);
}
