using Microsoft.Extensions.Logging;
using System.Text.RegularExpressions;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Domain.Entities.Analytics;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

/// <summary>
/// Reusing the assignment bank: view an assignment, give it again to a session of a class with the same subject and
/// grade, or take it out of the bank. Giving again makes an independent copy (own questions, attempts and grades)
/// that remembers its original (<see cref="Assignment.SourceAssignmentId"/>, <see cref="AssignmentQuestion.SourceQuestionId"/>):
/// copies stay out of the bank, and figures / published visuals are read through the original.
/// </summary>
public sealed partial class AssignmentService
{
    public async Task<BankAssignmentDetailDto> GetBankAssignmentDetailAsync(Guid assignmentId, CancellationToken cancellationToken = default)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(currentUser, userRepository, logger, cancellationToken);
        var source = await RequireBankSourceAsync(assignmentId, teacher.TeacherId, cancellationToken);
        var facts = await assignmentRepository.GetClassFactsAsync(source.ClassId, cancellationToken);
        var reuses = await assignmentRepository.GetBankReusesAsync(source.AssignmentId, cancellationToken);
        var questions = source.Questions
            .Where(q => !q.IsDeleted)
            .OrderBy(q => q.OrderIndex)
            .Select(q => new BankQuestionDto(q.QuestionId, q.OrderIndex, q.QuestionType, q.Content, q.Score,
                q.Options.Where(o => !o.IsDeleted).OrderBy(o => o.OrderIndex)
                    .Select(o => new BankQuestionOptionDto(o.Content, o.IsCorrect)).ToList()))
            .ToList();
        return new BankAssignmentDetailDto(source.AssignmentId, source.Title, source.Description, source.IsExam, source.Status,
            source.ClassId, facts?.ClassName, facts?.GradeLevel, source.TotalScore, source.DurationMinutes, source.CreatedAt,
            source.ConcurrencyToken, questions, reuses);
    }

    public async Task<IReadOnlyList<BankReuseTargetDto>> GetBankReuseTargetsAsync(Guid assignmentId, CancellationToken cancellationToken = default)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(currentUser, userRepository, logger, cancellationToken);
        var source = await RequireBankSourceAsync(assignmentId, teacher.TeacherId, cancellationToken);
        var facts = await assignmentRepository.GetClassFactsAsync(source.ClassId, cancellationToken)
                    ?? throw new NotFoundException("Không tìm thấy lớp của bài tập gốc.");
        var now = DateTime.UtcNow;
        return await assignmentRepository.GetBankReuseTargetsAsync(teacher.TeacherId, facts.SubjectId, facts.GradeLevel,
            source.ClassId, now, now.Add(MaxSessionLookahead), cancellationToken);
    }

    public async Task<ReusedAssignmentDto> ReuseBankAssignmentAsync(
        Guid assignmentId, ReuseBankAssignmentInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(currentUser, userRepository, logger, cancellationToken);
        var source = await RequireBankSourceAsync(assignmentId, teacher.TeacherId, cancellationToken);
        if (!IsBankVisible(source))
            throw new ConflictException("Bài tập này không còn trong kho.", "ASSIGNMENT_NOT_IN_BANK");

        if (input.SessionId == Guid.Empty)
            throw new BadRequestException("Chọn buổi học để giao bài.", "INVALID_SESSION");
        var deadlineUtc = NormalizeUtc(input.Deadline);
        if (deadlineUtc <= DateTime.UtcNow)
            throw new BadRequestException("Hạn làm bài phải ở thời điểm tương lai.", "INVALID_DEADLINE");
        if (input.DurationMinutes is <= 0)
            throw new BadRequestException(
                "Thời lượng làm bài phải là số nguyên dương hoặc để trống (không giới hạn).", "INVALID_DURATION");
        var title = string.IsNullOrWhiteSpace(input.Title) ? source.Title : input.Title.Trim();
        if (title.Length > 255)
            throw new BadRequestException("Tên bài tập tối đa 255 ký tự.", "INVALID_TITLE");

        var session = await RequireReuseSessionAsync(source, input.SessionId, teacher.TeacherId, cancellationToken);

        var copy = CopyForReuse(source, session.ClassId, session.SessionId, session.Lesson?.LessonId, title, deadlineUtc,
            input.DurationMinutes, teacher.TeacherId);
        await assignmentRepository.AddAssignmentAsync(copy, cancellationToken);

        // Essay rubrics are indexed per question by the grading AI: the copy has new question ids.
        var subject = await subjectRepository.GetByIdAsync(session.Class.SubjectId, cancellationToken);
        await EnqueueOfficialRubricIngestAsync(copy, subject?.SubjectName, GradeIdOf(session.Class.GradeLevel), cancellationToken);

        var studentUserIds = await classRepository.GetActiveStudentUserIdsForClassAsync(copy.ClassId, cancellationToken) ?? [];
        await notificationOutboxWriter.EnqueueAsync(
            NotificationEvents.AssignmentPublished(copy.AssignmentId, copy.ClassId, copy.Title,
                session.StartDateTime, session.EndDateTime, deadlineUtc, studentUserIds),
            cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Bank reuse: SourceAssignmentId={SourceId} given again as AssignmentId={AssignmentId} to ClassId={ClassId}, SessionId={SessionId}, TeacherId={TeacherId}",
            source.AssignmentId, copy.AssignmentId, copy.ClassId, copy.SessionId, teacher.TeacherId);
        return new ReusedAssignmentDto(copy.AssignmentId, source.AssignmentId, copy.ClassId, session.SessionId, copy.Title,
            deadlineUtc, copy.Questions.Count);
    }

    /// <summary>The session a bank assignment is given to: the teacher's own, still ahead, and of a class with the same subject and grade.</summary>
    private async Task<ClassSession> RequireReuseSessionAsync(Assignment source, Guid sessionId, Guid teacherId, CancellationToken cancellationToken)
    {
        var session = await scheduleRepository.GetSessionWithDetailsAsync(sessionId, asNoTracking: true, cancellationToken);
        if (session is null || session.IsDeleted)
            throw new BadRequestException("Buổi học không tồn tại.", "SESSION_NOT_FOUND");
        if (session.Class is null || session.Class.TeacherId != teacherId)
            throw new ForbiddenException("Bạn chỉ giao được bài cho lớp của mình.");
        if (!string.Equals(session.Status, SessionStatus.Scheduled.ToString(), StringComparison.OrdinalIgnoreCase))
            throw new ConflictException("Buổi học không còn ở trạng thái Scheduled.", "SESSION_NOT_AVAILABLE");
        var startUtc = NormalizeUtc(session.StartDateTime);
        if (startUtc <= DateTime.UtcNow)
            throw new ConflictException("Buổi học đã qua thời gian bắt đầu.", "SESSION_NOT_AVAILABLE");
        if (startUtc > DateTime.UtcNow.Add(MaxSessionLookahead))
            throw new BadRequestException("Chỉ được chọn buổi học trong vòng 180 ngày tới.", "INVALID_SESSION");

        var sourceClass = await assignmentRepository.GetClassFactsAsync(source.ClassId, cancellationToken)
                          ?? throw new NotFoundException("Không tìm thấy lớp của bài tập gốc.");
        if (session.Class.SubjectId != sourceClass.SubjectId
            || !string.Equals(session.Class.GradeLevel, sourceClass.GradeLevel, StringComparison.OrdinalIgnoreCase))
            throw new BadRequestException("Chỉ giao lại được cho lớp cùng khối, cùng môn với bài gốc.", "SESSION_CLASS_MISMATCH");
        return session;
    }

    /// <summary>Takes one assignment out of the bank. The assignment, its attempts and grades stay in the class.</summary>
    public Task<BankAssignmentDto> RemoveBankAssignmentAsync(Guid assignmentId, Guid expectedVersion, CancellationToken cancellationToken = default)
        => WriteBankAsync<BankAssignmentDto>(async (teacherId, folders) =>
        {
            ValidateBankId(assignmentId);
            var assignment = await assignmentRepository.GetBankAssignmentAsync(assignmentId, cancellationToken)
                ?? throw new NotFoundException("Assignment", assignmentId);
            if (assignment.CreatedByTeacherId != teacherId) throw BankForbidden();
            RequireBankVersion(assignment.ConcurrencyToken, expectedVersion);
            if (!IsBankVisible(assignment))
                throw new ConflictException("This assignment is not in the bank.", "ASSIGNMENT_NOT_IN_BANK");
            TouchBankAncestors(assignment.FolderId, folders);
            assignment.FolderId = null;
            assignment.IsRemovedFromBank = true;
            assignment.BankRemovedAt = DateTime.UtcNow;
            assignment.BankRemovedByUserId = currentUser.UserId;
            return () => MapBankAssignment(assignment);
        }, cancellationToken);

    /// <summary>The import job that holds the figures of an assignment: its own, or its original's for a bank copy.</summary>
    private static Guid FigureSourceId(Assignment assignment) => assignment.SourceAssignmentId ?? assignment.AssignmentId;

    private async Task<Assignment> RequireBankSourceAsync(Guid assignmentId, Guid teacherId, CancellationToken cancellationToken)
    {
        ValidateBankId(assignmentId);
        var source = await assignmentRepository.GetBankSourceWithContentAsync(assignmentId, cancellationToken)
                     ?? throw new NotFoundException("Assignment", assignmentId);
        if (source.CreatedByTeacherId != teacherId) throw BankForbidden();
        if (source.SourceAssignmentId is not null)
            throw new BadRequestException("Đây là bản giao lại; hãy dùng bài gốc trong kho.", "ASSIGNMENT_IS_COPY");
        return source;
    }

    private Assignment CopyForReuse(Assignment source, Guid classId, Guid sessionId, Guid? lessonId, string title,
        DateTime deadlineUtc, int? durationMinutes, Guid teacherId)
    {
        var copy = new Assignment
        {
            AssignmentId = Guid.NewGuid(),
            ClassId = classId,
            SessionId = sessionId,
            LessonId = lessonId,
            Title = title,
            Description = source.Description,
            IsExam = source.IsExam,
            AssignmentType = source.AssignmentType,
            AllowLateSubmission = source.AllowLateSubmission,
            AIGenerated = source.AIGenerated,
            Deadline = deadlineUtc,
            DurationMinutes = durationMinutes,
            TotalScore = source.TotalScore,
            CreatedByTeacherId = teacherId,
            CreatedByUserId = currentUser.UserId,
            Status = AssignmentStatuses.Published,
            SourceAssignmentId = source.SourceAssignmentId ?? source.AssignmentId
        };

        foreach (var question in source.Questions.Where(q => !q.IsDeleted).OrderBy(q => q.OrderIndex))
        {
            var questionId = Guid.NewGuid();
            var cloned = new AssignmentQuestion
            {
                QuestionId = questionId,
                AssignmentId = copy.AssignmentId,
                SourceQuestionId = question.SourceQuestionId ?? question.QuestionId,
                QuestionType = question.QuestionType,
                Content = question.Content,
                Score = question.Score,
                OrderIndex = question.OrderIndex,
                Rubric = question.Rubric,
                TeacherReferenceJson = question.TeacherReferenceJson,
                CurriculumNodeId = question.CurriculumNodeId,
                CognitiveLevel = question.CognitiveLevel,
                TagSource = question.TagSource,
                TagConfidence = question.TagConfidence,
                TagConfirmed = question.TagConfirmed,
                MatchingText = question.MatchingText,
                PublishedQuestionVersion = question.PublishedQuestionVersion,
                PublishedSnapshotHash = question.PublishedSnapshotHash,
                PublishedVisualOperationId = question.PublishedVisualOperationId
            };
            foreach (var option in question.Options.Where(o => !o.IsDeleted).OrderBy(o => o.OrderIndex))
                cloned.Options.Add(new AssignmentQuestionOption
                {
                    QuestionId = questionId,
                    Content = option.Content,
                    IsCorrect = option.IsCorrect,
                    OrderIndex = option.OrderIndex
                });
            foreach (var topic in question.QuestionTopics.Where(t => !t.IsDeleted))
                cloned.QuestionTopics.Add(new QuestionTopic { QuestionId = questionId, TopicId = topic.TopicId });
            copy.Questions.Add(cloned);
        }

        foreach (var attachment in source.Attachments.Where(a => !a.IsDeleted))
            copy.Attachments.Add(new AssignmentAttachment
            {
                AssignmentId = copy.AssignmentId,
                FileUrl = attachment.FileUrl,
                FileName = attachment.FileName,
                FileType = attachment.FileType
            });
        return copy;
    }

    /// <summary>"Grade9" → "grade_9" (the form the rubric ingest expects).</summary>
    private static string? GradeIdOf(string gradeLevel)
    {
        var digits = Regex.Match(gradeLevel ?? string.Empty, @"\d+").Value;
        return digits.Length == 0 ? null : $"grade_{digits}";
    }
}
