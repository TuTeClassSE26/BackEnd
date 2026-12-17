using FluentValidation;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Time;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Schedules;

/// <summary>
/// Điều phối các ca sử dụng của module lịch học.
/// File được chia theo vùng trách nhiệm: buổi học, mẫu lịch lặp, truy vấn lịch,
/// tạo lịch, sinh/đối soát lịch lặp, phân quyền và chuẩn hóa dữ liệu.
/// </summary>
public sealed partial class ScheduleService(
    IScheduleRepository scheduleRepository,
    IClassRepository classRepository,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    IAssignmentRepository assignmentRepository,
    IValidator<UpdateSessionInput> updateSessionInputValidator,
    IValidator<UpdateSessionStatusInput> updateSessionStatusInputValidator,
    IValidator<UpdatePatternInput> updatePatternInputValidator,
    IValidator<ConvertToRecurringInput> convertToRecurringInputValidator,
    ICurrentUser currentUser,
    IDateTime dateTime,
    IValidator<CreateScheduleInput> createScheduleValidator,
    ILogger<ScheduleService> logger,
    INotificationOutboxWriter notificationOutboxWriter,
    IValidator<SaveAttendanceInput>? saveAttendanceInputValidator = null,
    IValidator<UpdateSessionLessonInput>? updateSessionLessonInputValidator = null,
    IValidator<CreateSessionCommentInput>? createSessionCommentInputValidator = null,
    IValidator<UpdateSessionCommentInput>? updateSessionCommentInputValidator = null) : IScheduleService
{
    private const string InvalidSessionIdCode = "Schedule.Session.SessionIdRequired";
    private const string InvalidPatternIdCode = "Schedule.Pattern.PatternIdRequired";
    private const string InvalidStatusCode = "Schedule.Session.InvalidStatus";
    private const string InvalidStatusTransitionCode = "Schedule.Session.InvalidStatusTransition";
    private const string StatusLockedCode = "Schedule.Session.StatusLocked";
    private const string SequenceLockedCode = "Schedule.Session.SequenceLocked";
    private const string PastCannotBeScheduledCode = "Schedule.Session.PastCannotBeScheduled";
    private const string AlreadyRecurringCode = "Schedule.Session.AlreadyRecurring";
    private const string OverlapCode = "Schedule.Session.Overlap";
    private const int PatternMaxWeeksCap = 52;
    private const int PatternDefaultOccurrenceCap = 50;

    #region Cấu hình lịch và quản lý buổi học

    public async Task<CalendarConfigDto> GetCalendarConfigAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        if (classId == Guid.Empty)
        {
            logger.LogWarning(
                "Calendar config rejected; ClassId is empty. RequestedByUserId={RequestedByUserId}, Outcome={Outcome}",
                currentUser.UserId,
                "Schedule.CalendarConfig.ClassIdRequired");
            throw new BadRequestException("Mã lớp học không được để trống.", "Schedule.CalendarConfig.ClassIdRequired");
        }

        var classEntity = await EnsureClassParticipantAsync(classId, cancellationToken);

        var duration = classEntity.ClassSettings?.SessionDurationMinutes
            ?? TeachingScheduleDefaults.DefaultSessionDurationMinutes;

        var teacher = classEntity.Teacher
            ?? throw new NotFoundException(nameof(TeacherProfile), classEntity.TeacherId);

        var config = new CalendarConfigDto(
            classEntity.ClassId,
            duration,
            new TeachingWindowDto(
                TeachingTimeParser.ToApiString(teacher.TeachingWindowStart),
                TeachingTimeParser.ToApiString(teacher.TeachingWindowEnd)));

        logger.LogInformation(
            "Calendar config loaded; RequestedByUserId={RequestedByUserId}, ClassId={ClassId}, " +
            "SessionDurationMinutes={SessionDurationMinutes}, TeachingWindowStart={TeachingWindowStart}, " +
            "TeachingWindowEnd={TeachingWindowEnd}",
            currentUser.UserId,
            config.ClassId,
            config.SessionDurationMinutes,
            config.TeachingWindow.Start,
            config.TeachingWindow.End);

        return config;
    }

    public async Task<SessionDetailDto> GetSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionId(sessionId);

        var user = await GetCurrentUserAsync(cancellationToken);
        var session = await scheduleRepository.GetSessionWithDetailsAsync(
                sessionId,
                asNoTracking: true,
                cancellationToken)
            ?? throw new NotFoundException(nameof(ClassSession), sessionId);

        if (user.StudentProfile is null ||
            !await scheduleRepository.HasAttendanceAccessAsync(sessionId, user.StudentProfile.StudentId, cancellationToken))
            await EnsureSessionParticipantAsync(user, session.Class, cancellationToken);

        logger.LogInformation(
            "Schedule session loaded; RequestedByUserId={RequestedByUserId}, SessionId={SessionId}, ClassId={ClassId}",
            user.UserId,
            session.SessionId,
            session.ClassId);

        return await MapSessionDetailAsync(
            session,
            includeAssignmentProgress: user.TeacherProfile is not null &&
                session.Class.TeacherId == user.TeacherProfile.TeacherId,
            cancellationToken: cancellationToken);
    }

    public async Task<DeleteSessionResultDto> DeleteSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionId(sessionId);

        var user = await GetCurrentUserAsync(cancellationToken);
        var session = await scheduleRepository.GetSessionWithDetailsAsync(
                sessionId,
                asNoTracking: false,
                cancellationToken)
            ?? throw new NotFoundException(nameof(ClassSession), sessionId);

        EnsureTeacherOwnsSessionClass(user, session);

        var effectiveStatus = ResolveEffectiveStatus(session);
        if (string.Equals(effectiveStatus, SessionStatus.Completed.ToString(), StringComparison.Ordinal))
        {
            throw new BadRequestException(
                "Buổi học đã hoàn thành, không thể xóa.",
                "Schedule.Session.CompletedCannotBeDeleted");
        }

        if (!string.Equals(session.Status, SessionStatus.Scheduled.ToString(), StringComparison.Ordinal))
        {
            throw new BadRequestException(
                "Chỉ buổi học đã xếp lịch mới có thể xóa.",
                InvalidStatusCode);
        }

        if (session.EndDateTime <= dateTime.UtcNow)
        {
            throw new BadRequestException(
                "Buổi học đã qua khung giờ, không thể xóa.",
                "Schedule.Session.PastCannotBeDeleted");
        }

        session.IsDeleted = true;
        var studentUserIds = await classRepository.GetActiveStudentUserIdsForClassAsync(
            session.ClassId,
            cancellationToken) ?? [];
        await notificationOutboxWriter.EnqueueAsync(
            NotificationEvents.ScheduleChanged(
                NotificationEventTypes.ScheduleDeleted,
                $"schedule.deleted:{session.SessionId:D}",
                session.ClassId,
                session.Class.ClassName,
                studentUserIds,
                "Buổi học đã bị xóa",
                NotificationEvents.BuildScheduleDeletedBody(
                    session.Class.ClassName,
                    session.StartDateTime,
                    session.EndDateTime)),
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Schedule session deleted; DeletedByUserId={DeletedByUserId}, SessionId={SessionId}, ClassId={ClassId}",
            user.UserId,
            session.SessionId,
            session.ClassId);

        return new DeleteSessionResultDto(session.SessionId, "Xóa buổi học thành công.");
    }

    public async Task<SessionDetailDto> UpdateSessionAsync(
        Guid sessionId,
        UpdateSessionInput input,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionId(sessionId);
        await updateSessionInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var user = await GetCurrentUserAsync(cancellationToken);
        SessionDetailDto? result = null;

        try
        {
            await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    result = await UpdateSessionInTransactionAsync(
                        sessionId,
                        input,
                        user,
                        dateTime.UtcNow,
                        transactionCancellationToken);
                },
                cancellationToken);
        }
        catch (TransactionConflictException)
        {
            throw new ConflictException(
                "Giáo viên đã có một buổi học khác trong khung giờ này.",
                OverlapCode);
        }

        return result ?? throw new InvalidOperationException("The session update transaction did not return a result.");
    }

    private async Task<SessionDetailDto> UpdateSessionInTransactionAsync(
        Guid sessionId,
        UpdateSessionInput input,
        User user,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var session = await scheduleRepository.GetSessionWithDetailsAsync(
                sessionId,
                asNoTracking: false,
                cancellationToken)
            ?? throw new NotFoundException(nameof(ClassSession), sessionId);

        EnsureTeacherOwnsSessionClass(user, session);

        if (string.Equals(session.Status, SessionStatus.Completed.ToString(), StringComparison.Ordinal))
        {
            throw new ConflictException(
                "Buổi học đã hoàn thành không thể chỉnh sửa.",
                SequenceLockedCode);
        }

        if (!string.Equals(session.Status, SessionStatus.Scheduled.ToString(), StringComparison.Ordinal))
        {
            throw new BadRequestException(
                "Chỉ buổi học đã xếp lịch mới có thể chỉnh sửa.",
                InvalidStatusCode);
        }

        ScheduleTimeRangeConstraints.EnsureValidTimeRange(
            input.StartDateTime,
            input.EndDateTime);

        EnsureFutureScheduleStart(input.StartDateTime, utcNow);

        var rangeStart = session.StartDateTime <= input.StartDateTime
            ? session.StartDateTime
            : input.StartDateTime;
        var rangeEnd = session.StartDateTime >= input.StartDateTime
            ? session.StartDateTime
            : input.StartDateTime;
        var affectedSessions = await scheduleRepository.GetActiveSessionsInClassRangeAsync(
            session.ClassId,
            rangeStart,
            rangeEnd,
            cancellationToken) ?? [];
        affectedSessions = affectedSessions
            .Where(item => !IsCancelledSession(item))
            .ToList();
        if (affectedSessions.All(item => item.SessionId != session.SessionId))
        {
            affectedSessions.Add(session);
        }

        if (affectedSessions.Any(item => IsLockedSequenceSession(item, utcNow)))
        {
            throw new ConflictException(
                "Khoảng di chuyển chứa buổi đã bắt đầu hoặc đã hoàn thành, không thể sắp xếp lại.",
                SequenceLockedCode);
        }

        var orderedSessions = affectedSessions
            .OrderBy(item => item.StartDateTime)
            .ThenBy(item => item.SessionId)
            .ToList();
        var targetSlots = orderedSessions
            .Where(item => item.SessionId != session.SessionId)
            .Select(item => (item.StartDateTime, item.EndDateTime))
            .Append((input.StartDateTime, input.EndDateTime))
            .OrderBy(slot => slot.StartDateTime)
            .ThenBy(slot => slot.EndDateTime)
            .ToList();

        await EnsureNoTeacherOverlapAsync(
            session.Class.TeacherId,
            orderedSessions.Select(item => item.SessionId).ToHashSet(),
            targetSlots,
            cancellationToken);

        var oldStart = session.StartDateTime;
        var oldEnd = session.EndDateTime;
        var oldLocation = session.Location;
        var oldMeetingLink = session.MeetingLink;

        for (var index = 0; index < orderedSessions.Count; index++)
        {
            orderedSessions[index].StartDateTime = targetSlots[index].StartDateTime;
            orderedSessions[index].EndDateTime = targetSlots[index].EndDateTime;
        }

        session.Location = NormalizeNullable(input.Location);
        session.MeetingLink = NormalizeNullable(input.MeetingLink);

        var studentUserIds = await classRepository.GetActiveStudentUserIdsForClassAsync(
            session.ClassId,
            cancellationToken) ?? [];
        await notificationOutboxWriter.EnqueueAsync(
            NotificationEvents.ScheduleChanged(
                NotificationEventTypes.ScheduleUpdated,
                $"schedule.updated:{session.SessionId:D}:{utcNow.Ticks}",
                session.ClassId,
                session.Class.ClassName,
                studentUserIds,
                "Lịch học đã thay đổi",
                NotificationEvents.BuildScheduleUpdatedBody(
                    session.Class.ClassName,
                    oldStart,
                    oldEnd,
                    session.StartDateTime,
                    session.EndDateTime,
                    oldLocation,
                    session.Location,
                    oldMeetingLink,
                    session.MeetingLink),
                session.SessionId),
            cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Schedule session updated; UpdatedByUserId={UpdatedByUserId}, SessionId={SessionId}, ClassId={ClassId}, " +
            "StartDateTime={StartDateTime}, EndDateTime={EndDateTime}",
            user.UserId,
            session.SessionId,
            session.ClassId,
            session.StartDateTime,
            session.EndDateTime);

        return await MapSessionDetailAsync(session, includeAssignmentProgress: true, cancellationToken: cancellationToken);
    }

    public async Task<SessionDetailDto> UpdateSessionStatusAsync(
        Guid sessionId,
        UpdateSessionStatusInput input,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionId(sessionId);
        await updateSessionStatusInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        if (!SessionStatusNormalizer.TryNormalize(input.Status, out var targetStatus) ||
            targetStatus is not (SessionStatus.Cancelled or SessionStatus.Scheduled))
        {
            throw new BadRequestException(
                "Trạng thái buổi học đích không được hỗ trợ.",
                InvalidStatusTransitionCode);
        }

        var targetStatusValue = targetStatus.ToString();
        var cancelledStatus = SessionStatus.Cancelled.ToString();
        var scheduledStatus = SessionStatus.Scheduled.ToString();

        var user = await GetCurrentUserAsync(cancellationToken);
        var session = await scheduleRepository.GetSessionWithDetailsAsync(
                sessionId,
                asNoTracking: false,
                cancellationToken)
            ?? throw new NotFoundException(nameof(ClassSession), sessionId);

        EnsureTeacherOwnsSessionClass(user, session);

        var effectiveStatus = ResolveEffectiveStatus(session);
        if (string.Equals(effectiveStatus, targetStatusValue, StringComparison.Ordinal))
        {
            return await MapSessionDetailAsync(session, includeAssignmentProgress: true, cancellationToken: cancellationToken);
        }

        if (string.Equals(effectiveStatus, SessionStatus.Completed.ToString(), StringComparison.Ordinal) ||
            session.EndDateTime <= dateTime.UtcNow)
        {
            throw new ConflictException(
                "Buổi học đã kết thúc hoặc trạng thái đã bị khóa.",
                StatusLockedCode);
        }

        if (string.Equals(session.Status, scheduledStatus, StringComparison.Ordinal) &&
            targetStatus == SessionStatus.Cancelled)
        {
            session.Status = cancelledStatus;
            session.CancellationReason = NormalizeNullable(input.CancellationReason);
            var studentUserIds = await classRepository.GetActiveStudentUserIdsForClassAsync(
                session.ClassId,
                cancellationToken) ?? [];
            await notificationOutboxWriter.EnqueueAsync(
                NotificationEvents.ScheduleChanged(
                    NotificationEventTypes.ScheduleCancelled,
                    $"schedule.cancelled:{session.SessionId:D}:{dateTime.UtcNow.Ticks}",
                    session.ClassId,
                    session.Class.ClassName,
                    studentUserIds,
                    "Buổi học đã hủy",
                    NotificationEvents.BuildScheduleCancelledBody(
                        session.Class.ClassName,
                        session.StartDateTime,
                        session.EndDateTime),
                    session.SessionId),
                cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        else if (string.Equals(session.Status, cancelledStatus, StringComparison.Ordinal) &&
                 targetStatus == SessionStatus.Scheduled)
        {
            var originalCancellationReason = session.CancellationReason;
            try
            {
                await unitOfWork.ExecuteInTransactionAsync(
                    async transactionCancellationToken =>
                    {
                        if (await scheduleRepository.HasTeacherOverlapAsync(
                                session.Class.TeacherId,
                                session.SessionId,
                                session.StartDateTime,
                                session.EndDateTime,
                                transactionCancellationToken))
                        {
                            throw new ConflictException(
                                "Không thể khôi phục vì giáo viên đã có buổi học khác trong khung giờ này.",
                                OverlapCode);
                        }

                        session.Status = scheduledStatus;
                        session.CancellationReason = null;
                        var studentUserIds = await classRepository.GetActiveStudentUserIdsForClassAsync(
                            session.ClassId,
                            transactionCancellationToken) ?? [];
                        await notificationOutboxWriter.EnqueueAsync(
                            NotificationEvents.ScheduleChanged(
                                NotificationEventTypes.ScheduleRestored,
                                $"schedule.restored:{session.SessionId:D}:{dateTime.UtcNow.Ticks}",
                                session.ClassId,
                                session.Class.ClassName,
                                studentUserIds,
                                "Buổi học đã khôi phục",
                                NotificationEvents.BuildScheduleRestoredBody(
                                    session.Class.ClassName,
                                    session.StartDateTime,
                                    session.EndDateTime),
                                session.SessionId),
                            transactionCancellationToken);
                        await unitOfWork.SaveChangesAsync(transactionCancellationToken);
                    },
                    cancellationToken);
            }
            catch (TransactionConflictException)
            {
                session.Status = cancelledStatus;
                session.CancellationReason = originalCancellationReason;
                throw new ConflictException(
                    "Không thể khôi phục vì lịch vừa được cập nhật đồng thời.",
                    OverlapCode);
            }
        }
        else
        {
            throw new BadRequestException(
                "Không thể chuyển buổi học sang trạng thái đã chọn.",
                InvalidStatusTransitionCode);
        }

        logger.LogInformation(
            "Schedule session status updated; UpdatedByUserId={UpdatedByUserId}, SessionId={SessionId}, ClassId={ClassId}, Status={Status}",
            user.UserId,
            session.SessionId,
            session.ClassId,
            session.Status);

        return await MapSessionDetailAsync(session, includeAssignmentProgress: true, cancellationToken: cancellationToken);
    }

    #endregion

    #region Quản lý mẫu lịch lặp

    public async Task<PatternDetailDto> GetPatternAsync(
        Guid patternId,
        CancellationToken cancellationToken = default)
    {
        EnsurePatternId(patternId);

        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var pattern = await scheduleRepository.GetPatternWithClassAsync(patternId, cancellationToken)
            ?? throw new NotFoundException(nameof(SchedulePattern), patternId);

        await EnsureClassParticipantAsync(pattern.ClassId, cancellationToken);

        var representative = await scheduleRepository.GetRepresentativeSessionForPatternAsync(
            patternId,
            dateTime.UtcNow,
            cancellationToken);

        var dto = new PatternDetailDto(
            pattern.PatternId,
            pattern.ClassId,
            ParseDaysOfWeek(pattern.DaysOfWeek),
            pattern.StartTime,
            pattern.EndTime,
            pattern.StartDate.Date,
            pattern.EndDate?.Date,
            RepeatEndTypeNormalizer.ToApi(pattern.RepeatEndType),
            pattern.Occurrences,
            representative?.Location,
            representative?.MeetingLink);

        logger.LogInformation(
            "Schedule pattern loaded; RequestedByUserId={RequestedByUserId}, PatternId={PatternId}, ClassId={ClassId}",
            currentUser.UserId,
            dto.PatternId,
            dto.ClassId);

        return dto;
    }

    public async Task<UpdatePatternResultDto> UpdatePatternAsync(
        Guid patternId,
        UpdatePatternInput input,
        CancellationToken cancellationToken = default)
    {
        EnsurePatternId(patternId);
        await updatePatternInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var user = await GetCurrentUserAsync(cancellationToken);
        UpdatePatternResultDto? result = null;

        try
        {
            await unitOfWork.ExecuteInTransactionAsync(
                async transactionCancellationToken =>
                {
                    result = await UpdatePatternInTransactionAsync(
                        patternId,
                        input,
                        user,
                        dateTime.UtcNow,
                        transactionCancellationToken);
                },
                cancellationToken);
        }
        catch (TransactionConflictException)
        {
            throw new ConflictException(
                "Giáo viên đã có một buổi học khác trong khung giờ này.",
                OverlapCode);
        }

        return result ?? throw new InvalidOperationException("The pattern update transaction did not return a result.");
    }

    public async Task<PatternUpdatePreviewDto> PreviewPatternUpdateAsync(
        Guid patternId,
        UpdatePatternInput input,
        CancellationToken cancellationToken = default)
    {
        EnsurePatternId(patternId);
        await updatePatternInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var user = await GetCurrentUserAsync(cancellationToken);
        var utcNow = dateTime.UtcNow;
        var draft = await BuildPatternUpdateDraftAsync(patternId, input, user, utcNow, cancellationToken);
        string? conflictMessage = null;
        try
        {
            await EnsureNoTeacherOverlapAsync(draft.Pattern.Class.TeacherId, draft.Plan, cancellationToken);
        }
        catch (ConflictException exception) when (exception.Code == OverlapCode)
        {
            conflictMessage = exception.Message;
        }

        var plan = draft.Plan;
        var slots = plan.Update
            .Select(item => new PatternPreviewSlotDto(
                item.Session.SessionId,
                item.Occurrence.StartDateTime,
                item.Occurrence.EndDateTime))
            .Concat(plan.Create.Select(occurrence => new PatternPreviewSlotDto(
                null,
                occurrence.StartDateTime,
                occurrence.EndDateTime)))
            .OrderBy(slot => slot.StartDateTime)
            .ToList();

        return new PatternUpdatePreviewDto(
            slots,
            plan.Update.Select(item => item.Session.SessionId)
                .Concat(plan.Delete.Select(session => session.SessionId))
                .ToList(),
            plan.Keep.Count,
            CountChangedUpdates(plan),
            plan.Create.Count,
            plan.Delete.Count,
            conflictMessage);
    }

    private async Task<UpdatePatternResultDto> UpdatePatternInTransactionAsync(
        Guid patternId,
        UpdatePatternInput input,
        User user,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var draft = await BuildPatternUpdateDraftAsync(patternId, input, user, utcNow, cancellationToken);
        var pattern = draft.Pattern;
        var classEntity = pattern.Class;
        var plan = draft.Plan;
        var normalizedRepeatType = draft.NormalizedRepeatType;

        var updatedCount = CountChangedUpdates(plan);
        var newLocation = NormalizeNullable(input.Location);
        var newMeetingLink = NormalizeNullable(input.MeetingLink);
        var changedSessions = plan.Update
            .Where(item =>
                item.Session.StartDateTime != item.Occurrence.StartDateTime ||
                item.Session.EndDateTime != item.Occurrence.EndDateTime ||
                !string.Equals(item.Session.Location, newLocation, StringComparison.Ordinal) ||
                !string.Equals(item.Session.MeetingLink, newMeetingLink, StringComparison.Ordinal))
            .Select(item => item.Session)
            .ToList();

        await EnsureNoTeacherOverlapAsync(
            classEntity.TeacherId,
            plan,
            cancellationToken);

        Guid activePatternId;
        Guid? closedPatternId = null;
        IReadOnlyList<ClassSession> createdSessions;
        var location = newLocation;
        var meetingLink = newMeetingLink;
        var storedRepeatType = RepeatEndTypeNormalizer.ToStored(input.RepeatType);
        var plannedDates = plan.Update.Select(item => item.Occurrence.Date)
            .Concat(plan.Create.Select(occurrence => occurrence.Date))
            .ToList();
        var patternEndDate = normalizedRepeatType == RepeatEndType.UntilDate && draft.TerminationChanged
            ? AsUtcDate(input.EndDate)
            : plannedDates.Count == 0
                ? AsUtcDate(input.EndDate)
                : AsUtcDate(plannedDates.Max());
        var activePatternStart = plannedDates.Count == 0
            ? draft.GenerationStart
            : AsUtcDate(plannedDates.Min());

        if (draft.CloseAndReplace)
        {
            // Các buổi tương lai còn giữ nguyên (trước ngày hiệu lực) cũng chuyển sang pattern mới,
            // để chuỗi lịch không bị tách: pattern cũ chỉ còn giữ lịch sử (buổi đã qua/đã khóa).
            var adoptedSessions = plan.Keep
                .Where(session => IsScheduledSession(session) && session.StartDateTime > utcNow)
                .ToList();
            if (adoptedSessions.Count > 0)
            {
                activePatternStart = AsUtcDate(MinDate(
                    activePatternStart,
                    adoptedSessions.Min(session => LocalSessionDate(session))));
                if (plannedDates.Count == 0 && !(normalizedRepeatType == RepeatEndType.UntilDate && draft.TerminationChanged))
                {
                    patternEndDate = AsUtcDate(adoptedSessions.Max(session => LocalSessionDate(session)));
                }
            }

            pattern.EndDate = AsUtcDate(MaxDate(pattern.StartDate, activePatternStart.AddDays(-1)));
            var newPattern = new SchedulePattern
            {
                PatternId = Guid.NewGuid(),
                ClassId = pattern.ClassId,
                DaysOfWeek = FormatDaysOfWeek(input.DaysOfWeek),
                StartTime = TeachingTimeParser.ToApiString(draft.StartTime),
                EndTime = TeachingTimeParser.ToApiString(draft.EndTime),
                StartDate = activePatternStart,
                EndDate = patternEndDate,
                RepeatEndType = storedRepeatType,
                Occurrences = normalizedRepeatType == RepeatEndType.AfterOccurrences
                    ? plannedDates.Count + adoptedSessions.Count
                    : null
            };
            scheduleRepository.AddPattern(newPattern);
            activePatternId = newPattern.PatternId;
            closedPatternId = pattern.PatternId;
            foreach (var session in adoptedSessions)
            {
                session.PatternId = newPattern.PatternId;
            }

            createdSessions = ApplyReconcile(plan, pattern.ClassId, newPattern.PatternId, location, meetingLink);
        }
        else
        {
            pattern.DaysOfWeek = FormatDaysOfWeek(input.DaysOfWeek);
            pattern.StartTime = TeachingTimeParser.ToApiString(draft.StartTime);
            pattern.EndTime = TeachingTimeParser.ToApiString(draft.EndTime);
            pattern.RepeatEndType = storedRepeatType;
            pattern.Occurrences = normalizedRepeatType == RepeatEndType.AfterOccurrences
                ? input.Occurrences
                : null;
            pattern.EndDate = patternEndDate;
            activePatternId = pattern.PatternId;
            createdSessions = ApplyReconcile(plan, pattern.ClassId, pattern.PatternId, location, meetingLink);
        }

        await EnqueuePatternUpdatedAsync(
            classEntity,
            pattern.PatternId,
            changedSessions.Concat(createdSessions).ToList(),
            plan.Delete.Count,
            utcNow,
            cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Schedule pattern updated; UpdatedByUserId={UpdatedByUserId}, PatternId={PatternId}, ClosedPatternId={ClosedPatternId}, " +
            "KeptCount={KeptCount}, UpdatedCount={UpdatedCount}, CreatedCount={CreatedCount}, DeletedCount={DeletedCount}",
            user.UserId,
            activePatternId,
            closedPatternId,
            plan.Keep.Count,
            updatedCount,
            plan.Create.Count,
            plan.Delete.Count);

        return new UpdatePatternResultDto(
            activePatternId,
            closedPatternId,
            plan.Keep.Count,
            updatedCount,
            plan.Create.Count,
            plan.Delete.Count,
            "Cập nhật lịch lặp thành công.");
    }

    /// <summary>
    /// Tính kế hoạch đối soát cho một lần sửa lịch lặp mà không ghi gì xuống DB.
    /// Dùng chung cho cả lưu thật và xem trước, để preview của FE khớp kết quả lưu.
    /// </summary>
    private async Task<PatternUpdateDraft> BuildPatternUpdateDraftAsync(
        Guid patternId,
        UpdatePatternInput input,
        User user,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var pattern = await scheduleRepository.GetPatternWithClassAsync(patternId, cancellationToken)
            ?? throw new NotFoundException(nameof(SchedulePattern), patternId);

        EnsureTeacherOwnsPatternClass(user, pattern);

        var effectiveFrom = AsUtcDate(
            (input.EffectiveFrom ?? VietnamDateTime.ToLocalDateTime(utcNow)).Date);
        var requestedStartDate = input.StartDate is null ? (DateTime?)null : AsUtcDate(input.StartDate.Value);
        var daysChanged = !AreDaysOfWeekEquivalent(pattern.DaysOfWeek, input.DaysOfWeek);
        var startDateChanged = requestedStartDate.HasValue && requestedStartDate.Value != pattern.StartDate.Date;
        var closeAndReplace = daysChanged || startDateChanged;

        var existingSessions = await scheduleRepository.GetSessionsByPatternIdAsync(patternId, cancellationToken);
        var effectiveDate = effectiveFrom.Date;
        var movableSessions = existingSessions
            .Where(session =>
                IsScheduledSession(session) &&
                session.StartDateTime > utcNow &&
                VietnamDateTime.ToLocalDateTime(session.StartDateTime).Date >= effectiveDate)
            .OrderBy(session => session.StartDateTime)
            .ThenBy(session => session.SessionId)
            .ToList();
        var movableCount = movableSessions.Count;
        var generationStart = ResolvePatternTargetStart(
            pattern,
            existingSessions,
            movableSessions,
            requestedStartDate,
            effectiveFrom,
            daysChanged,
            startDateChanged);

        TeachingTimeParser.TryParse(input.StartTime, out var startTime);
        TeachingTimeParser.TryParse(input.EndTime, out var endTime);
        var sampleStart = VietnamDateTime.ToUtc(generationStart, startTime);
        var sampleEnd = VietnamDateTime.ToUtc(generationStart, endTime);
        ScheduleTimeRangeConstraints.EnsureValidTimeRange(sampleStart, sampleEnd);

        var reservedSessions = existingSessions
            .Where(session =>
                IsLockedPatternSession(session, utcNow) &&
                VietnamDateTime.ToLocalDateTime(session.StartDateTime).Date >= effectiveDate)
            .ToList();
        var terminationChanged = HasTerminationChanged(pattern, input);
        var normalizedRepeatType = RepeatEndTypeNormalizer.Normalize(input.RepeatType);

        // Đổi thứ nhưng giữ nguyên điều kiện kết thúc: chỉ dời các buổi đang có trong khoảng tuần của chúng,
        // không suy ra số buổi bằng "số tuần × số thứ" (đếm dư khi tuần đầu/cuối chỉ có một phần).
        DateTime? reshapeUntil = daysChanged && !terminationChanged && movableCount > 0
            ? StartOfWeek(LocalSessionDate(movableSessions[^1])).AddDays(6)
            : null;
        var targetOccurrenceCount = !terminationChanged
            ? daysChanged
                ? reshapeUntil.HasValue ? (int?)null : input.DaysOfWeek.Distinct().Count()
                : movableCount
            : normalizedRepeatType == RepeatEndType.AfterOccurrences
                ? input.Occurrences
                : null;
        var generationInput = reshapeUntil.HasValue
            ? new GeneratePatternOccurrencesInput(
                input.DaysOfWeek,
                input.StartTime,
                input.EndTime,
                generationStart,
                nameof(RepeatEndType.UntilDate),
                null,
                // Dư vài tuần để buổi phải lùi sang tuần sau (vướng buổi giữ nguyên) vẫn có chỗ.
                reshapeUntil.Value.AddDays(7 * 4))
            : terminationChanged && normalizedRepeatType == RepeatEndType.UntilDate
                ? new GeneratePatternOccurrencesInput(
                    input.DaysOfWeek,
                    input.StartTime,
                    input.EndTime,
                    generationStart,
                    input.RepeatType,
                    input.Occurrences,
                    input.EndDate)
                : new GeneratePatternOccurrencesInput(
                    input.DaysOfWeek,
                    input.StartTime,
                    input.EndTime,
                    generationStart,
                    nameof(RepeatEndType.AfterOccurrences),
                    (targetOccurrenceCount ?? 0) + reservedSessions.Count,
                    null);
        var generatedOccurrences = GeneratePatternOccurrences(generationInput);
        if (generatedOccurrences.Any(occurrence => occurrence.StartDateTime <= utcNow))
        {
            throw new ConflictException(
                "Không thể chuyển buổi học về thời điểm đã qua. Vui lòng chọn ngày và giờ khác.",
                PastCannotBeScheduledCode);
        }

        var availableOccurrences = generatedOccurrences
            .Where(occurrence => reservedSessions.All(session =>
                occurrence.StartDateTime >= session.EndDateTime ||
                occurrence.EndDateTime <= session.StartDateTime))
            .ToList();
        var occurrences = targetOccurrenceCount.HasValue
            ? availableOccurrences.Take(targetOccurrenceCount.Value).ToList()
            : availableOccurrences;
        var plan = daysChanged
            ? ReconcileChangedWeekdays(
                existingSessions,
                ParseDaysOfWeek(pattern.DaysOfWeek),
                input.DaysOfWeek,
                occurrences,
                effectiveFrom,
                utcNow,
                reshapeUntil)
            : ReconcileSessions(existingSessions, occurrences, effectiveFrom, utcNow);

        if (plan.Update.Any(item => item.Occurrence.StartDateTime <= utcNow) ||
            plan.Create.Any(occurrence => occurrence.StartDateTime <= utcNow))
        {
            throw new ConflictException(
                "Không thể chuyển buổi học về thời điểm đã qua. Vui lòng chọn ngày và giờ khác.",
                PastCannotBeScheduledCode);
        }

        return new PatternUpdateDraft(
            pattern,
            plan,
            generationStart,
            closeAndReplace,
            terminationChanged,
            normalizedRepeatType,
            startTime,
            endTime);
    }

    private static int CountChangedUpdates(ReconcileSessionPlan plan)
        => plan.Update.Count(item =>
            item.Session.StartDateTime != item.Occurrence.StartDateTime ||
            item.Session.EndDateTime != item.Occurrence.EndDateTime);

    private sealed record PatternUpdateDraft(
        SchedulePattern Pattern,
        ReconcileSessionPlan Plan,
        DateTime GenerationStart,
        bool CloseAndReplace,
        bool TerminationChanged,
        RepeatEndType NormalizedRepeatType,
        TimeOnly StartTime,
        TimeOnly EndTime);

    public async Task<ConvertToRecurringResultDto> ConvertToRecurringAsync(
        Guid sessionId,
        ConvertToRecurringInput input,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionId(sessionId);
        await convertToRecurringInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var user = await GetCurrentUserAsync(cancellationToken);
        var session = await scheduleRepository.GetSessionWithDetailsAsync(
                sessionId,
                asNoTracking: false,
                cancellationToken)
            ?? throw new NotFoundException(nameof(ClassSession), sessionId);

        EnsureTeacherOwnsSessionClass(user, session);

        if (!string.Equals(session.Status, SessionStatus.Scheduled.ToString(), StringComparison.Ordinal))
        {
            throw new BadRequestException(
                "Chỉ buổi học đã xếp lịch mới có thể chuyển thành lịch lặp lại.",
                InvalidStatusCode);
        }

        if (session.PatternId is not null)
        {
            throw new BadRequestException(
                "Buổi học này đã thuộc về một lịch lặp lại trước đó.",
                AlreadyRecurringCode);
        }

        var generationStart = AsUtcDate(input.StartDate);
        TeachingTimeParser.TryParse(input.StartTime, out var startTime);
        TeachingTimeParser.TryParse(input.EndTime, out var endTime);
        var sampleStart = VietnamDateTime.ToUtc(generationStart, startTime);
        var sampleEnd = VietnamDateTime.ToUtc(generationStart, endTime);
        ScheduleTimeRangeConstraints.EnsureValidTimeRange(sampleStart, sampleEnd);

        var occurrences = GeneratePatternOccurrences(new GeneratePatternOccurrencesInput(
            input.DaysOfWeek,
            input.StartTime,
            input.EndTime,
            generationStart,
            input.RepeatType,
            input.Occurrences,
            input.EndDate));

        if (occurrences.Count == 0)
        {
            throw new BadRequestException(
                "Không có buổi học nào phù hợp với ngày học và thời hạn lặp đã chọn.",
                "Schedule.Pattern.NoOccurrences");
        }

        if (occurrences.Any(occurrence => occurrence.StartDateTime <= dateTime.UtcNow))
        {
            throw new ConflictException(
                "Không thể chuyển buổi học về thời điểm đã qua. Vui lòng chọn ngày và giờ khác.",
                PastCannotBeScheduledCode);
        }

        // Buổi gốc trở thành một buổi của lịch lặp: giữ ngày nếu ngày đó thuộc lịch mới,
        // ngược lại dời sang buổi lặp đầu tiên để không sinh thừa buổi lệch thứ.
        var sourceLocalDate = LocalSessionDate(session);
        var sourceOccurrence = occurrences.FirstOrDefault(occurrence => occurrence.Date.Date == sourceLocalDate)
            ?? occurrences[0];
        var sourceStart = sourceOccurrence.StartDateTime;
        var sourceEnd = sourceOccurrence.EndDateTime;

        var createOccurrences = occurrences
            .Where(occurrence => !ReferenceEquals(occurrence, sourceOccurrence))
            .ToList();

        var pendingSlots = createOccurrences
            .Select(occurrence => (Start: occurrence.StartDateTime, End: occurrence.EndDateTime))
            .Append((Start: sourceStart, End: sourceEnd))
            .ToList();

        foreach (var (start, end) in pendingSlots)
        {
            if (await scheduleRepository.HasTeacherOverlapAsync(
                    session.Class.TeacherId,
                    session.SessionId,
                    start,
                    end,
                    cancellationToken))
            {
                throw new ConflictException(
                    "Giáo viên đã có một buổi học khác trong khung giờ này.",
                    OverlapCode);
            }
        }

        for (var i = 0; i < pendingSlots.Count; i++)
        {
            for (var j = i + 1; j < pendingSlots.Count; j++)
            {
                if (pendingSlots[i].Start < pendingSlots[j].End &&
                    pendingSlots[i].End > pendingSlots[j].Start)
                {
                    throw new ConflictException(
                        "Giáo viên đã có một buổi học khác trong khung giờ này.",
                        OverlapCode);
                }
            }
        }

        var location = NormalizeNullable(input.Location);
        var meetingLink = NormalizeNullable(input.MeetingLink);
        var patternId = Guid.NewGuid();
        var pattern = new SchedulePattern
        {
            PatternId = patternId,
            ClassId = session.ClassId,
            DaysOfWeek = FormatDaysOfWeek(input.DaysOfWeek),
            StartTime = TeachingTimeParser.ToApiString(startTime),
            EndTime = TeachingTimeParser.ToApiString(endTime),
            StartDate = generationStart,
            EndDate = AsUtcDate(input.EndDate),
            RepeatEndType = RepeatEndTypeNormalizer.ToStored(input.RepeatType),
            Occurrences = input.Occurrences
        };
        scheduleRepository.AddPattern(pattern);

        session.PatternId = patternId;
        session.StartDateTime = sourceStart;
        session.EndDateTime = sourceEnd;
        session.Location = location;
        session.MeetingLink = meetingLink;

        if (createOccurrences.Count > 0)
        {
            var createdSessions = createOccurrences.Select(occurrence => new ClassSession
            {
                SessionId = Guid.NewGuid(),
                ClassId = session.ClassId,
                PatternId = patternId,
                StartDateTime = occurrence.StartDateTime,
                EndDateTime = occurrence.EndDateTime,
                Location = location,
                MeetingLink = meetingLink,
                Status = SessionStatus.Scheduled.ToString(),
                Lesson = new Lesson { Title = string.Empty }
            }).ToList();

            scheduleRepository.AddSessions(createdSessions);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        var generatedSessionsCount = 1 + createOccurrences.Count;

        logger.LogInformation(
            "Session converted to recurring; UpdatedByUserId={UpdatedByUserId}, SourceSessionId={SourceSessionId}, " +
            "PatternId={PatternId}, GeneratedSessionsCount={GeneratedSessionsCount}",
            user.UserId,
            session.SessionId,
            patternId,
            generatedSessionsCount);

        return new ConvertToRecurringResultDto(
            patternId,
            session.SessionId,
            generatedSessionsCount,
            "Đã chuyển buổi thành lịch lặp.");
    }

    #endregion

    #region Truy vấn lịch và danh sách lớp có quyền truy cập

    public async Task<ScheduleCalendarResponseDto> GetCalendarAsync(
        DateTime startDate,
        DateTime endDate,
        Guid? classId = null,
        CancellationToken cancellationToken = default)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        if (endDate < startDate)
        {
            throw new BadRequestException("Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.", "Schedule.InvalidDateRange");
        }

        var userId = currentUser.UserId.Value;
        var accessibleClasses = await scheduleRepository.GetUserAccessibleClassesAsync(userId, cancellationToken);

        var classItems = accessibleClasses
            .Select(c => new ClassItemDto(
                c.ClassId,
                c.ClassName,
                c.Subject?.SubjectName ?? string.Empty,
                IsFocused: classId.HasValue && c.ClassId == classId.Value))
            .ToList();

        List<Guid> targetClassIds;
        if (classId.HasValue)
        {
            if (!accessibleClasses.Any(c => c.ClassId == classId.Value))
            {
                throw new ForbiddenException("Bạn không có quyền truy cập vào lớp học này.");
            }
            targetClassIds = [classId.Value];
        }
        else
        {
            targetClassIds = accessibleClasses.Select(c => c.ClassId).ToList();
        }

        var sessions = await scheduleRepository.GetSessionsForCalendarAsync(
            targetClassIds,
            startDate,
            endDate,
            cancellationToken);

        Guid? studentId = (await userRepository.GetByIdWithProfilesAsync(userId, true, cancellationToken))
            ?.StudentProfile?.StudentId;
        Dictionary<Guid, string> attendanceBySession = [];
        if (studentId is Guid sid && sessions.Count > 0)
        {
            attendanceBySession = await scheduleRepository.GetAttendanceStatusesForStudentAsync(
                sessions.Select(session => session.SessionId).ToList(),
                sid,
                cancellationToken);
        }

        var sessionDtos = sessions.Select(s =>
        {
            var isOnline = !string.IsNullOrWhiteSpace(s.MeetingLink);
            var locationDisplay = !string.IsNullOrWhiteSpace(s.Location)
                ? s.Location
                : (isOnline ? "• Online" : "Chưa xếp phòng");

            var isFocused = !classId.HasValue || s.ClassId == classId.Value;
            var isMuted = !isFocused;

            return new CalendarSessionDto(
                SessionId: s.SessionId,
                ClassId: s.ClassId,
                PatternId: s.PatternId,
                ClassName: s.Class?.ClassName ?? string.Empty,
                SubjectName: s.Class?.Subject?.SubjectName ?? string.Empty,
                StartDateTime: s.StartDateTime,
                EndDateTime: s.EndDateTime,
                TimeDisplay: $"{VietnamDateTime.ToLocalDateTime(s.StartDateTime):HH:mm} - {VietnamDateTime.ToLocalDateTime(s.EndDateTime):HH:mm}",
                IsOnline: isOnline,
                LocationDisplay: locationDisplay,
                Location: s.Location,
                MeetingLink: s.MeetingLink,
                Status: ResolveEffectiveStatus(s),
                IsFocused: isFocused,
                IsMuted: isMuted,
                MyAttendanceStatus: studentId is null
                    ? null
                    : attendanceBySession.GetValueOrDefault(s.SessionId)
            );
        }).ToList();

        var dateRange = new CalendarDateRangeDto(startDate, endDate);
        return new ScheduleCalendarResponseDto(dateRange, classId, classItems, sessionDtos);
    }

    public async Task<IReadOnlyList<ClassItemDto>> GetMyClassesAsync(
        CancellationToken cancellationToken = default)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        var accessibleClasses = await scheduleRepository.GetUserAccessibleClassesAsync(userId, cancellationToken);

        return accessibleClasses
            .Select(c => new ClassItemDto(
                c.ClassId,
                c.ClassName,
                c.Subject?.SubjectName ?? string.Empty,
                IsFocused: false,
                ClassStatus: c.Status))
            .ToList();
    }

    #endregion

    #region Điều phối tạo lịch

    public async Task<CreateScheduleResultDto> CreateScheduleAsync(
        CreateScheduleInput input,
        CancellationToken cancellationToken = default)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        await createScheduleValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var userId = currentUser.UserId.Value;
        var classEntity = await classRepository.GetByIdWithDetailsAsync(input.ClassId, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassEntity), input.ClassId);

        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        if (user.TeacherProfile is null || classEntity.TeacherId != user.TeacherProfile.TeacherId)
        {
            throw new ForbiddenException("Chỉ giáo viên sở hữu lớp học này mới có quyền tạo lịch học.");
        }

        if (!input.IsRecurring)
        {
            return await CreateSingleScheduleAsync(input, classEntity.TeacherId, cancellationToken);
        }

        return await CreateRecurringScheduleAsync(input, classEntity.TeacherId, cancellationToken);
    }

    #endregion

    #region Sinh và đối soát lịch lặp khi chỉnh sửa

    #region Kiểm tra xung đột lịch của giáo viên

    private async Task EnsureNoTeacherOverlapAsync(
        Guid teacherId,
        ReconcileSessionPlan plan,
        CancellationToken cancellationToken)
    {
        var excludedIds = plan.Delete.Select(session => session.SessionId)
            .Concat(plan.Update.Select(item => item.Session.SessionId))
            .ToHashSet();

        var pendingSlots = plan.Update
            .Select(item => (item.Occurrence.StartDateTime, item.Occurrence.EndDateTime))
            .Concat(plan.Create.Select(occurrence => (occurrence.StartDateTime, occurrence.EndDateTime)))
            .ToList();

        await EnsureNoTeacherOverlapAsync(
            teacherId,
            excludedIds,
            pendingSlots,
            cancellationToken);
    }

    private async Task EnsureNoTeacherOverlapAsync(
        Guid teacherId,
        IReadOnlyCollection<Guid> excludedIds,
        IReadOnlyList<(DateTime StartDateTime, DateTime EndDateTime)> pendingSlots,
        CancellationToken cancellationToken)
    {

        foreach (var (start, end) in pendingSlots)
        {
            if (await scheduleRepository.HasTeacherOverlapAsync(
                    teacherId,
                    excludedIds,
                    start,
                    end,
                    cancellationToken))
            {
                throw new ConflictException(
                    "Giáo viên đã có một buổi học khác trong khung giờ này.",
                    OverlapCode);
            }
        }

        for (var i = 0; i < pendingSlots.Count; i++)
        {
            for (var j = i + 1; j < pendingSlots.Count; j++)
            {
                if (pendingSlots[i].StartDateTime < pendingSlots[j].EndDateTime &&
                    pendingSlots[i].EndDateTime > pendingSlots[j].StartDateTime)
                {
                    throw new ConflictException(
                        "Giáo viên đã có một buổi học khác trong khung giờ này.",
                        OverlapCode);
                }
            }
        }
    }

    #endregion

    #region Áp dụng kế hoạch đối soát vào session

    private IReadOnlyList<ClassSession> ApplyReconcile(
        ReconcileSessionPlan plan,
        Guid classId,
        Guid activePatternId,
        string? location,
        string? meetingLink)
    {
        foreach (var session in plan.Delete)
        {
            session.IsDeleted = true;
        }

        foreach (var item in plan.Update)
        {
            item.Session.StartDateTime = item.Occurrence.StartDateTime;
            item.Session.EndDateTime = item.Occurrence.EndDateTime;
            item.Session.PatternId = activePatternId;
            item.Session.Location = location;
            item.Session.MeetingLink = meetingLink;
        }

        if (plan.Create.Count == 0)
        {
            return [];
        }

        var createdSessions = plan.Create.Select(occurrence => new ClassSession
        {
            SessionId = Guid.NewGuid(),
            ClassId = classId,
            PatternId = activePatternId,
            StartDateTime = occurrence.StartDateTime,
            EndDateTime = occurrence.EndDateTime,
            Location = location,
            MeetingLink = meetingLink,
            Status = SessionStatus.Scheduled.ToString(),
            Lesson = new Lesson { Title = string.Empty }
        }).ToList();

        scheduleRepository.AddSessions(createdSessions);
        return createdSessions;
    }

    #endregion

    #region Sinh các lần diễn ra từ mẫu lịch lặp

    private static IReadOnlyList<ScheduleOccurrence> GeneratePatternOccurrences(GeneratePatternOccurrencesInput input)
    {
        if (input.DaysOfWeek.Count == 0)
        {
            return [];
        }

        if (!TeachingTimeParser.TryParse(input.StartTime, out var startTime) ||
            !TeachingTimeParser.TryParse(input.EndTime, out var endTime))
        {
            return [];
        }

        var mode = RepeatEndTypeNormalizer.Normalize(input.RepeatEndType);
        var startDate = input.StartDate.Date;
        var targetOccurrences = input.Occurrences ?? PatternDefaultOccurrenceCap;
        var maxEndDate = mode == RepeatEndType.UntilDate
            ? input.EndDate?.Date ?? startDate.AddMonths(6)
            : startDate.AddDays(7 * Math.Max(PatternDefaultOccurrenceCap, targetOccurrences));
        var maxWeeks = Math.Max(PatternMaxWeeksCap, targetOccurrences + 1);
        var isUntilDate = mode == RepeatEndType.UntilDate;
        var isOccurrences = mode is RepeatEndType.AfterOccurrences;

        var occurrences = new List<ScheduleOccurrence>();
        var currentDate = startDate;
        var weekCount = 0;

        while (weekCount < maxWeeks && currentDate <= maxEndDate)
        {
            var weekStartDate = currentDate;

            foreach (var dayOfWeek in input.DaysOfWeek.Distinct().OrderBy(day => day))
            {
                var dayOffset = ((int)dayOfWeek - (int)weekStartDate.DayOfWeek + 7) % 7;
                var sessionDate = weekStartDate.AddDays(dayOffset);

                if (sessionDate < startDate)
                {
                    continue;
                }

                if (isUntilDate && input.EndDate.HasValue && sessionDate > input.EndDate.Value.Date)
                {
                    continue;
                }

                if (isOccurrences && occurrences.Count >= targetOccurrences)
                {
                    break;
                }

                var startDateTime = VietnamDateTime.ToUtc(sessionDate, startTime);
                var endDateTime = VietnamDateTime.ToUtc(sessionDate, endTime);
                occurrences.Add(new ScheduleOccurrence(sessionDate, startDateTime, endDateTime));
            }

            if (isOccurrences && occurrences.Count >= targetOccurrences)
            {
                break;
            }

            currentDate = currentDate.AddDays(7);
            weekCount++;
        }

        return occurrences
            .OrderBy(occurrence => occurrence.StartDateTime)
            .ToList();
    }

    #endregion

    #region Đối soát session hiện có với lịch mới

    private static ReconcileSessionPlan ReconcileSessions(
        IReadOnlyList<ClassSession> existingSessions,
        IReadOnlyList<ScheduleOccurrence> occurrences,
        DateTime effectiveFrom,
        DateTime utcNow)
    {
        var effectiveDate = effectiveFrom.Date;
        var keep = new List<ClassSession>();
        var movable = new List<ClassSession>();

        foreach (var session in existingSessions
                     .OrderBy(item => item.StartDateTime)
                     .ThenBy(item => item.SessionId))
        {
            var sessionDate = VietnamDateTime.ToLocalDateTime(session.StartDateTime).Date;
            if (sessionDate < effectiveDate ||
                IsLockedPatternSession(session, utcNow))
            {
                keep.Add(session);
                continue;
            }

            if (IsScheduledSession(session))
            {
                movable.Add(session);
                continue;
            }

            keep.Add(session);
        }

        var targetOccurrences = occurrences
            .OrderBy(occurrence => occurrence.StartDateTime)
            .ToList();
        var pairedCount = Math.Min(movable.Count, targetOccurrences.Count);
        var update = Enumerable.Range(0, pairedCount)
            .Select(index => new ReconcileSessionUpdate(movable[index], targetOccurrences[index]))
            .ToList();
        var delete = movable.Skip(pairedCount).ToList();
        var create = targetOccurrences.Skip(pairedCount).ToList();

        return new ReconcileSessionPlan(keep, update, delete, create);
    }

    private static ReconcileSessionPlan ReconcileChangedWeekdays(
        IReadOnlyList<ClassSession> existingSessions,
        IReadOnlyList<DayOfWeek> oldDays,
        IReadOnlyList<DayOfWeek> newDays,
        IReadOnlyList<ScheduleOccurrence> occurrences,
        DateTime effectiveFrom,
        DateTime utcNow,
        DateTime? reshapeUntil = null)
    {
        var effectiveDate = effectiveFrom.Date;
        var keep = new List<ClassSession>();
        var movable = new List<ClassSession>();

        foreach (var session in existingSessions
                     .OrderBy(item => item.StartDateTime)
                     .ThenBy(item => item.SessionId))
        {
            var sessionDate = VietnamDateTime.ToLocalDateTime(session.StartDateTime).Date;
            if (sessionDate < effectiveDate ||
                IsLockedPatternSession(session, utcNow))
            {
                keep.Add(session);
                continue;
            }

            if (IsScheduledSession(session))
            {
                movable.Add(session);
                continue;
            }

            keep.Add(session);
        }

        var keptDays = oldDays.Intersect(newDays).ToHashSet();
        var removedDays = oldDays.Except(newDays).Distinct().OrderBy(day => day).ToList();
        var addedDays = newDays.Except(oldDays).Distinct().OrderBy(day => day).ToList();
        var removedWithSessions = removedDays
            .Where(day => movable.Any(session => LocalSessionDate(session).DayOfWeek == day))
            .ToList();
        var pairCount = Math.Min(removedWithSessions.Count, addedDays.Count);
        var dayMap = new Dictionary<DayOfWeek, DayOfWeek>();
        for (var index = 0; index < pairCount; index++)
        {
            dayMap[removedWithSessions[index]] = addedDays[index];
        }

        var unpairedRemoved = removedWithSessions.Skip(pairCount).ToHashSet();
        var available = occurrences
            .OrderBy(occurrence => occurrence.StartDateTime)
            .ToList();
        var used = new HashSet<int>();
        var updates = new List<ReconcileSessionUpdate>();
        var deletes = new List<ClassSession>();

        foreach (var session in movable)
        {
            var localDate = LocalSessionDate(session);
            if (keptDays.Contains(localDate.DayOfWeek))
            {
                var match = TakeOccurrence(available, used, localDate, utcNow);
                if (match is null)
                {
                    deletes.Add(session);
                    continue;
                }

                updates.Add(new ReconcileSessionUpdate(session, match));
                continue;
            }

            if (dayMap.TryGetValue(localDate.DayOfWeek, out var targetDay))
            {
                var match = TakeMappedOccurrence(
                    available,
                    used,
                    localDate,
                    targetDay,
                    utcNow,
                    keep);
                if (match is null)
                {
                    deletes.Add(session);
                    continue;
                }

                updates.Add(new ReconcileSessionUpdate(session, match));
                continue;
            }

            if (unpairedRemoved.Contains(localDate.DayOfWeek) || removedDays.Contains(localDate.DayOfWeek))
            {
                deletes.Add(session);
            }
            else
            {
                keep.Add(session);
            }
        }

        // Khi chỉ đổi thứ (reshapeUntil có giá trị), mỗi buổi cũ đã được dời 1-1 ở trên;
        // chỉ tạo thêm buổi cho thứ mới thật sự (không thay cho thứ bị bỏ) và trong khoảng tuần của chuỗi.
        var unpairedAdded = addedDays.Skip(pairCount).ToHashSet();
        var creates = available
            .Where((occurrence, index) =>
                !used.Contains(index) &&
                (reshapeUntil is null ||
                 (unpairedAdded.Contains(occurrence.Date.DayOfWeek) && occurrence.Date.Date <= reshapeUntil.Value.Date)))
            .ToList();
        return new ReconcileSessionPlan(keep, updates, deletes, creates);
    }

    private static int CountSessionWeeks(IReadOnlyList<ClassSession> sessions)
        => sessions
            .Select(session => StartOfWeek(LocalSessionDate(session)))
            .Distinct()
            .Count();

    private static DateTime LocalSessionDate(ClassSession session)
        => VietnamDateTime.ToLocalDateTime(session.StartDateTime).Date;

    private static ScheduleOccurrence? TakeMappedOccurrence(
        IReadOnlyList<ScheduleOccurrence> occurrences,
        HashSet<int> used,
        DateTime sourceDate,
        DayOfWeek targetDay,
        DateTime utcNow,
        IReadOnlyList<ClassSession> keptSessions)
    {
        var candidate = DateInWeek(StartOfWeek(sourceDate), targetDay);
        for (var attempt = 0; attempt < 52; attempt++)
        {
            if (!ConflictsWithKeptSession(candidate, keptSessions))
            {
                var match = TakeOccurrence(occurrences, used, candidate, utcNow);
                if (match is not null)
                {
                    return match;
                }
            }

            candidate = candidate.AddDays(7);
        }

        return null;
    }

    private static ScheduleOccurrence? TakeOccurrence(
        IReadOnlyList<ScheduleOccurrence> occurrences,
        HashSet<int> used,
        DateTime date,
        DateTime utcNow)
    {
        for (var index = 0; index < occurrences.Count; index++)
        {
            if (used.Contains(index))
            {
                continue;
            }

            var occurrence = occurrences[index];
            if (occurrence.Date.Date != date.Date || occurrence.StartDateTime <= utcNow)
            {
                continue;
            }

            used.Add(index);
            return occurrence;
        }

        return null;
    }

    private static bool ConflictsWithKeptSession(
        DateTime targetDate,
        IReadOnlyList<ClassSession> keptSessions)
    {
        var targetWeek = StartOfWeek(targetDate);
        return keptSessions.Any(session =>
        {
            var keptDate = LocalSessionDate(session);
            return StartOfWeek(keptDate) == targetWeek && keptDate >= targetDate.Date;
        });
    }

    private static DateTime DateInWeek(DateTime weekMonday, DayOfWeek day)
    {
        var offset = day == DayOfWeek.Sunday ? 6 : (int)day - (int)DayOfWeek.Monday;
        return weekMonday.AddDays(offset);
    }

    private static bool IsScheduledSession(ClassSession session)
        => string.Equals(session.Status, SessionStatus.Scheduled.ToString(), StringComparison.Ordinal);

    private static bool IsCancelledSession(ClassSession session)
        => string.Equals(session.Status, SessionStatus.Cancelled.ToString(), StringComparison.Ordinal);

    private static bool HasLockedStatus(ClassSession session)
        => string.Equals(session.Status, SessionStatus.Completed.ToString(), StringComparison.Ordinal) ||
           string.Equals(session.Status, SessionStatus.Cancelled.ToString(), StringComparison.Ordinal);

    private static bool IsLockedSequenceSession(ClassSession session, DateTime utcNow)
        => session.StartDateTime <= utcNow || HasLockedStatus(session);

    private static bool IsLockedPatternSession(ClassSession session, DateTime utcNow)
        => session.StartDateTime <= utcNow || HasLockedStatus(session);

    private static void EnsureFutureScheduleStart(DateTime targetStartDateTime, DateTime utcNow)
    {
        if (targetStartDateTime <= utcNow)
        {
            throw new ConflictException(
                "Không thể chuyển buổi học về thời điểm đã qua. Vui lòng chọn ngày và giờ khác.",
                PastCannotBeScheduledCode);
        }
    }

    private static DateTime ResolvePatternTargetStart(
        SchedulePattern pattern,
        IReadOnlyList<ClassSession> existingSessions,
        IReadOnlyList<ClassSession> movableSessions,
        DateTime? requestedStartDate,
        DateTime effectiveFrom,
        bool daysChanged,
        bool startDateChanged)
    {
        if (!daysChanged || movableSessions.Count == 0)
        {
            return AsUtcDate(
                daysChanged || startDateChanged
                    ? MaxDate(requestedStartDate ?? effectiveFrom, effectiveFrom)
                    : MaxDate(pattern.StartDate, effectiveFrom));
        }

        var firstMovableDate = VietnamDateTime
            .ToLocalDateTime(movableSessions[0].StartDateTime)
            .Date;
        var targetStart = StartOfWeek(firstMovableDate);

        var latestKeptDate = existingSessions
            .Select(session => VietnamDateTime.ToLocalDateTime(session.StartDateTime).Date)
            .Where(sessionDate => sessionDate < effectiveFrom.Date)
            .OrderByDescending(sessionDate => sessionDate)
            .Cast<DateTime?>()
            .FirstOrDefault();

        if (latestKeptDate.HasValue)
        {
            targetStart = MaxDate(targetStart, latestKeptDate.Value.AddDays(1));
        }

        if (startDateChanged && requestedStartDate.HasValue)
        {
            targetStart = MaxDate(targetStart, requestedStartDate.Value);
        }

        return AsUtcDate(targetStart);
    }

    private static DateTime StartOfWeek(DateTime date)
    {
        const DayOfWeek firstDayOfWeek = DayOfWeek.Monday;
        var daysSinceMonday = ((int)date.DayOfWeek - (int)firstDayOfWeek + 7) % 7;
        return AsUtcDate(date.Date.AddDays(-daysSinceMonday));
    }

    #endregion

    #region Chuyển đổi và so sánh ngày trong tuần

    private static bool AreDaysOfWeekEquivalent(string? stored, IReadOnlyList<DayOfWeek> incoming)
    {
        var left = ParseDaysOfWeek(stored).ToHashSet();
        var right = incoming.Distinct().ToHashSet();
        return left.SetEquals(right);
    }

    private static bool HasTerminationChanged(SchedulePattern pattern, UpdatePatternInput input)
    {
        var storedMode = RepeatEndTypeNormalizer.Normalize(pattern.RepeatEndType);
        var requestedMode = RepeatEndTypeNormalizer.Normalize(input.RepeatType);
        if (storedMode != requestedMode)
        {
            return true;
        }

        return requestedMode switch
        {
            RepeatEndType.AfterOccurrences => pattern.Occurrences != input.Occurrences,
            RepeatEndType.UntilDate => pattern.EndDate?.Date != input.EndDate?.Date,
            _ => false
        };
    }

    private static string FormatDaysOfWeek(IReadOnlyList<DayOfWeek> days)
        => string.Join(",", days.Distinct());

    private static IReadOnlyList<DayOfWeek> ParseDaysOfWeek(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        var days = new List<DayOfWeek>();
        foreach (var token in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (TryParseDayOfWeek(token, out var day) && !days.Contains(day))
            {
                days.Add(day);
            }
        }

        return days;
    }

    private static bool TryParseDayOfWeek(string token, out DayOfWeek day)
    {
        day = default;
        if (Enum.TryParse(token, ignoreCase: true, out day) && Enum.IsDefined(day))
        {
            return true;
        }

        day = token.ToLowerInvariant() switch
        {
            "mon" or "monday" => DayOfWeek.Monday,
            "tue" or "tues" or "tuesday" => DayOfWeek.Tuesday,
            "wed" or "wednesday" => DayOfWeek.Wednesday,
            "thu" or "thur" or "thurs" or "thursday" => DayOfWeek.Thursday,
            "fri" or "friday" => DayOfWeek.Friday,
            "sat" or "saturday" => DayOfWeek.Saturday,
            "sun" or "sunday" => DayOfWeek.Sunday,
            _ => (DayOfWeek)(-1)
        };

        return Enum.IsDefined(day);
    }

    #endregion

    #endregion

    #region Tạo mới lịch học

    // Tạo các buổi học độc lập, không gắn với mẫu lịch lặp.
    private async Task<CreateScheduleResultDto> CreateSingleScheduleAsync(
        CreateScheduleInput input,
        Guid teacherId,
        CancellationToken cancellationToken)
    {
        var sessionsToCreate = new List<ClassSession>();
        var baseDate = input.StartDate.Date;

        foreach (var daySchedule in input.DailySchedules)
        {
            var dayOffset = ((int)daySchedule.DayOfWeek - (int)baseDate.DayOfWeek + 7) % 7;
            var targetDate = baseDate.AddDays(dayOffset);

            foreach (var slot in daySchedule.TimeSlots)
            {
                TeachingTimeParser.TryParse(slot.StartTime, out var startTime);
                TeachingTimeParser.TryParse(slot.EndTime, out var endTime);

                var startDateTime = VietnamDateTime.ToUtc(targetDate, startTime);
                var endDateTime = VietnamDateTime.ToUtc(targetDate, endTime);

                var session = new ClassSession
                {
                    SessionId = Guid.NewGuid(),
                    ClassId = input.ClassId,
                    PatternId = null,
                    StartDateTime = startDateTime,
                    EndDateTime = endDateTime,
                    Location = string.IsNullOrWhiteSpace(input.Location) ? null : input.Location.Trim(),
                    MeetingLink = string.IsNullOrWhiteSpace(input.MeetingLink) ? null : input.MeetingLink.Trim(),
                    Status = SessionStatus.Scheduled.ToString()
                };

                sessionsToCreate.Add(session);
            }
        }

        await EnsureNewSessionsHaveNoConflictAsync(input.ClassId, teacherId, sessionsToCreate, cancellationToken);

        await scheduleRepository.AddSessionsAsync(sessionsToCreate, cancellationToken);
        await EnqueueScheduleCreatedAsync(input.ClassId, sessionsToCreate, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Single schedule sessions created; ClassId={ClassId}, CreatedCount={Count}",
            input.ClassId,
            sessionsToCreate.Count);

        return new CreateScheduleResultDto(
            sessionsToCreate.Count,
            PatternId: null,
            Message: "Tạo lịch học thành công!");
    }

    // Tạo mẫu lịch lặp và toàn bộ các buổi học phát sinh từ DailySchedules.
    private async Task<CreateScheduleResultDto> CreateRecurringScheduleAsync(
        CreateScheduleInput input,
        Guid teacherId,
        CancellationToken cancellationToken)
    {
        var pattern = new SchedulePattern
        {
            PatternId = Guid.NewGuid(),
            ClassId = input.ClassId,
            DaysOfWeek = string.Join(",", input.DailySchedules.Select(d => d.DayOfWeek.ToString())),
            StartTime = input.DailySchedules.FirstOrDefault()?.TimeSlots.FirstOrDefault()?.StartTime ?? "00:00",
            EndTime = input.DailySchedules.FirstOrDefault()?.TimeSlots.FirstOrDefault()?.EndTime ?? "00:00",
            StartDate = AsUtcDate(input.StartDate),
            EndDate = AsUtcDate(input.EndDate),
            RepeatEndType = input.RepeatType ?? nameof(RepeatEndType.None),
            Occurrences = input.Occurrences
        };

        var sessionsToCreate = new List<ClassSession>();
        var currentDate = input.StartDate.Date;
        var maxEndDate = input.EndDate?.Date ?? input.StartDate.Date.AddMonths(6);
        var targetOccurrences = input.Occurrences ?? 50;

        var weekCount = 0;
        const int maxWeeksCap = 26;

        while (weekCount < maxWeeksCap && currentDate <= maxEndDate)
        {
            var weekStartDate = currentDate;

            foreach (var daySchedule in input.DailySchedules)
            {
                var dayOffset = ((int)daySchedule.DayOfWeek - (int)weekStartDate.DayOfWeek + 7) % 7;
                var sessionDate = weekStartDate.AddDays(dayOffset);

                if (sessionDate < input.StartDate.Date)
                {
                    continue;
                }

                if (input.RepeatType == "UntilDate" && input.EndDate.HasValue && sessionDate > input.EndDate.Value.Date)
                {
                    continue;
                }

                foreach (var slot in daySchedule.TimeSlots)
                {
                    if (input.RepeatType == "Occurrences" && sessionsToCreate.Count >= targetOccurrences)
                    {
                        break;
                    }

                    TeachingTimeParser.TryParse(slot.StartTime, out var startTime);
                    TeachingTimeParser.TryParse(slot.EndTime, out var endTime);

                    var startDateTime = VietnamDateTime.ToUtc(sessionDate, startTime);
                    var endDateTime = VietnamDateTime.ToUtc(sessionDate, endTime);

                    var session = new ClassSession
                    {
                        SessionId = Guid.NewGuid(),
                        ClassId = input.ClassId,
                        PatternId = pattern.PatternId,
                        StartDateTime = startDateTime,
                        EndDateTime = endDateTime,
                        Location = string.IsNullOrWhiteSpace(input.Location) ? null : input.Location.Trim(),
                        MeetingLink = string.IsNullOrWhiteSpace(input.MeetingLink) ? null : input.MeetingLink.Trim(),
                        Status = SessionStatus.Scheduled.ToString()
                    };

                    sessionsToCreate.Add(session);
                }

                if (input.RepeatType == "Occurrences" && sessionsToCreate.Count >= targetOccurrences)
                {
                    break;
                }
            }

            if (input.RepeatType == "Occurrences" && sessionsToCreate.Count >= targetOccurrences)
            {
                break;
            }

            currentDate = currentDate.AddDays(7);
            weekCount++;
        }

        await EnsureNewSessionsHaveNoConflictAsync(input.ClassId, teacherId, sessionsToCreate, cancellationToken);

        await scheduleRepository.AddPatternAsync(pattern, cancellationToken);
        await scheduleRepository.AddSessionsAsync(sessionsToCreate, cancellationToken);
        await EnqueueScheduleCreatedAsync(input.ClassId, sessionsToCreate, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Recurring schedule created; PatternId={PatternId}, ClassId={ClassId}, SessionsCount={Count}",
            pattern.PatternId,
            input.ClassId,
            sessionsToCreate.Count);

        return new CreateScheduleResultDto(
            sessionsToCreate.Count,
            PatternId: pattern.PatternId,
            Message: "Tạo lịch học lặp lại thành công!");
    }

    private async Task EnqueuePatternUpdatedAsync(
        ClassEntity classEntity,
        Guid patternId,
        IReadOnlyList<ClassSession> changedSessions,
        int deletedCount,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        if (changedSessions.Count == 0 && deletedCount == 0)
        {
            return;
        }

        var studentUserIds = await classRepository.GetActiveStudentUserIdsForClassAsync(
            classEntity.ClassId,
            cancellationToken) ?? [];
        var firstSession = changedSessions
            .OrderBy(s => s.StartDateTime)
            .ThenBy(s => s.SessionId)
            .FirstOrDefault();
        await notificationOutboxWriter.EnqueueAsync(
            NotificationEvents.ScheduleChanged(
                NotificationEventTypes.ScheduleUpdated,
                $"schedule.pattern_updated:{patternId:D}:{utcNow.Ticks}",
                classEntity.ClassId,
                classEntity.ClassName,
                studentUserIds,
                "Lịch học đã thay đổi",
                firstSession is null
                    ? $"Lịch học định kỳ của lớp {classEntity.ClassName} đã thay đổi, {deletedCount} buổi đã bị bỏ."
                    : NotificationEvents.BuildPatternUpdatedBody(
                        classEntity.ClassName,
                        firstSession.StartDateTime,
                        firstSession.EndDateTime),
                firstSession?.SessionId),
            cancellationToken);
    }

    private async Task EnqueueScheduleCreatedAsync(
        Guid classId,
        IReadOnlyList<ClassSession> sessions,
        CancellationToken cancellationToken)
    {
        if (sessions.Count == 0)
        {
            return;
        }

        var studentUserIds = await classRepository.GetActiveStudentUserIdsForClassAsync(
            classId,
            cancellationToken) ?? [];
        var classEntity = await classRepository.GetByIdAsync(classId, cancellationToken);
        var className = classEntity?.ClassName ?? "lớp học";
        var operationId = sessions.Min(s => s.SessionId);
        var firstSession = sessions.OrderBy(s => s.StartDateTime).ThenBy(s => s.SessionId).First();
        await notificationOutboxWriter.EnqueueAsync(
            NotificationEvents.ScheduleChanged(
                NotificationEventTypes.ScheduleCreated,
                $"schedule.created:{operationId:D}",
                classId,
                className,
                studentUserIds,
                "Lịch học mới",
                NotificationEvents.BuildScheduleCreatedBody(
                    className,
                    sessions.Count,
                    firstSession.StartDateTime,
                    firstSession.EndDateTime),
                firstSession.SessionId),
            cancellationToken);
    }

    #endregion

    #region Tiện ích dùng chung

    #region Xác thực người dùng và phân quyền lịch học

    /// <summary>
    /// Cho phép giáo viên sở hữu lớp hoặc học sinh đang ghi danh và còn hoạt động.
    /// </summary>
    private async Task<ClassEntity> EnsureClassParticipantAsync(
        Guid classId,
        CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        var classEntity = await classRepository.GetByIdWithDetailsAsync(classId, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassEntity), classId);

        if (user.TeacherProfile is not null &&
            classEntity.TeacherId == user.TeacherProfile.TeacherId)
        {
            return classEntity;
        }

        if (user.StudentProfile is not null)
        {
            var enrolled = await classRepository.ActiveEnrollmentExistsAsync(
                classId,
                user.StudentProfile.StudentId,
                cancellationToken);
            if (enrolled)
            {
                return classEntity;
            }
        }

        logger.LogWarning(
            "Calendar config denied; user is not a participant. RequestedByUserId={RequestedByUserId}, ClassId={ClassId}",
            userId,
            classId);
        throw new ForbiddenException("Bạn không có quyền truy cập vào lớp học này.");
    }

    private async Task<User> GetCurrentUserAsync(CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        return await userRepository.GetByIdWithProfilesAsync(
                userId,
                asNoTracking: true,
                cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);
    }

    private async Task EnsureSessionParticipantAsync(
        User user,
        ClassEntity classEntity,
        CancellationToken cancellationToken)
    {
        if (user.TeacherProfile is not null &&
            classEntity.TeacherId == user.TeacherProfile.TeacherId)
        {
            return;
        }

        if (user.StudentProfile is not null &&
            await classRepository.ActiveEnrollmentExistsAsync(
                classEntity.ClassId,
                user.StudentProfile.StudentId,
                cancellationToken))
        {
            return;
        }

        logger.LogWarning(
            "Schedule session access denied; RequestedByUserId={RequestedByUserId}, ClassId={ClassId}",
            user.UserId,
            classEntity.ClassId);
        throw new ForbiddenException("Bạn không có quyền truy cập vào buổi học này.");
    }

    private static void EnsureTeacherOwnsSessionClass(User user, ClassSession session)
    {
        if (user.TeacherProfile is null ||
            session.Class.TeacherId != user.TeacherProfile.TeacherId)
        {
            throw new ForbiddenException("Chỉ giáo viên sở hữu lớp học mới có quyền thực hiện thao tác trên buổi học.");
        }
        if (session.Lesson?.AttendanceOpenedAt is not null)
            throw new ConflictException("Buổi học đã có điểm danh, không thể thay đổi lịch.", "Attendance.ScheduleLocked");
    }

    private static void EnsureTeacherOwnsPatternClass(User user, SchedulePattern pattern)
    {
        if (user.TeacherProfile is null ||
            pattern.Class.TeacherId != user.TeacherProfile.TeacherId)
        {
            throw new ForbiddenException("Chỉ giáo viên sở hữu lớp học mới có quyền chỉnh sửa lịch lặp.");
        }
    }

    #endregion

    #region Kiểm tra định danh đầu vào

    private static void EnsurePatternId(Guid patternId)
    {
        if (patternId == Guid.Empty)
        {
            throw new BadRequestException("Mã lịch lặp không được để trống.", InvalidPatternIdCode);
        }
    }

    private static void EnsureSessionId(Guid sessionId)
    {
        if (sessionId == Guid.Empty)
        {
            throw new BadRequestException("Mã buổi học không được để trống.", InvalidSessionIdCode);
        }
    }

    #endregion

    #region Ánh xạ DTO và chuẩn hóa dữ liệu

    private async Task<SessionDetailDto> MapSessionDetailAsync(
        ClassSession session,
        bool includeAssignmentProgress,
        CancellationToken cancellationToken)
    {
        var assignmentProgress = await assignmentRepository.GetPublishedAssignmentProgressBySessionAsync(
            session.ClassId,
            session.SessionId,
            cancellationToken);

        return new SessionDetailDto(
            session.SessionId,
            session.ClassId,
            session.Class.ClassName,
            session.Class.Subject.SubjectName,
            session.PatternId,
            session.StartDateTime,
            session.EndDateTime,
            ResolveEffectiveStatus(session),
            session.Location,
            session.MeetingLink,
            session.CancellationReason,
            session.Class.ClassSettings?.SessionDurationMinutes
                ?? TeachingScheduleDefaults.DefaultSessionDurationMinutes,
            session.Lesson is null
                ? null
                : new LessonSummaryDto(
                    session.Lesson.LessonId,
                    session.Lesson.Title,
                    session.Lesson.ContentSummary,
                    // Every caller sets includeAssignmentProgress only for the class teacher; the note is private to them.
                    includeAssignmentProgress ? session.Lesson.TeacherNote : null),
            assignmentProgress.Assignments.Select(assignment => new SessionAssignmentSummaryDto(
                AssignmentId: assignment.AssignmentId,
                Title: assignment.Title,
                IsExam: assignment.IsExam,
                AssignmentType: assignment.AssignmentType,
                Deadline: assignment.Deadline,
                DurationMinutes: assignment.DurationMinutes,
                TotalScore: assignment.TotalScore,
                Status: assignment.Status,
                SubmittedCount: includeAssignmentProgress
                    ? assignmentProgress.SubmittedCountByAssignmentId.GetValueOrDefault(assignment.AssignmentId)
                    : null,
                TotalStudentCount: includeAssignmentProgress
                    ? assignmentProgress.TotalStudentCount
                    : null)).ToList());
    }

    private string ResolveEffectiveStatus(ClassSession session)
    {
        if (string.Equals(session.Status, SessionStatus.Scheduled.ToString(), StringComparison.Ordinal) &&
            session.EndDateTime <= dateTime.UtcNow)
        {
            return SessionStatus.Completed.ToString();
        }

        return session.Status;
    }

    private static string? NormalizeNullable(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // Kiểm tra trùng giờ cho TẤT CẢ các buổi sẽ được tạo (kể cả các buổi lặp ở những tuần sau):
    // trùng với buổi đã có của lớp, với buổi của lớp khác cùng giáo viên, hoặc trùng nhau trong cùng lần tạo.
    private async Task EnsureNewSessionsHaveNoConflictAsync(
        Guid classId,
        Guid teacherId,
        IReadOnlyList<ClassSession> newSessions,
        CancellationToken cancellationToken)
    {
        var ordered = newSessions
            .OrderBy(session => session.StartDateTime)
            .ThenBy(session => session.EndDateTime)
            .ToList();

        for (var index = 1; index < ordered.Count; index++)
        {
            if (ordered[index].StartDateTime < ordered[index - 1].EndDateTime)
            {
                throw new BadRequestException(
                    BuildConflictMessage(ordered[index].StartDateTime, ordered[index].EndDateTime),
                    "ScheduleConflict");
            }
        }

        foreach (var session in ordered)
        {
            var conflictsWithClass = await scheduleRepository.HasConflictingSessionAsync(
                classId,
                session.StartDateTime,
                session.EndDateTime,
                excludeSessionId: null,
                cancellationToken);

            if (conflictsWithClass || await scheduleRepository.HasTeacherOverlapAsync(
                    teacherId,
                    Array.Empty<Guid>(),
                    session.StartDateTime,
                    session.EndDateTime,
                    cancellationToken))
            {
                logger.LogWarning(
                    "Schedule conflict detected for ClassId={ClassId}, TeacherId={TeacherId}, Start={Start}, End={End}",
                    classId,
                    teacherId,
                    session.StartDateTime,
                    session.EndDateTime);
                throw new BadRequestException(
                    BuildConflictMessage(session.StartDateTime, session.EndDateTime),
                    "ScheduleConflict");
            }
        }
    }

    /// <summary>
    /// Describes the requested slot that collides with an existing session, in Vietnam time (the
    /// teacher typed it in Vietnam time; the UTC instant would read 7 hours early).
    /// </summary>
    private static string BuildConflictMessage(DateTime startUtc, DateTime endUtc)
    {
        var start = VietnamDateTime.ToLocalDateTime(startUtc);
        var end = VietnamDateTime.ToLocalDateTime(endUtc);
        return $"Buổi học bị trùng khung giờ! Khung giờ {start:HH:mm} đến {end:HH:mm} ngày {start:dd/MM/yyyy} trùng với một buổi học đã có trong lịch dạy của giáo viên.";
    }

    private static DateTime AsUtcDate(DateTime value)
        => DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);

    private static DateTime? AsUtcDate(DateTime? value)
        => value is null ? null : AsUtcDate(value.Value);

    private static DateTime MinDate(DateTime left, DateTime right)
        => left.Date <= right.Date ? left.Date : right.Date;

    private static DateTime MaxDate(DateTime left, DateTime right)
        => left.Date >= right.Date ? left.Date : right.Date;

    #endregion

    #endregion
}
