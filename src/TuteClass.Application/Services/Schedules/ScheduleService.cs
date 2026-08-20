using FluentValidation;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Time;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Schedules;

/// <summary>
/// Schedules use cases. Inject repositories/ports and implement additional methods in this class.
/// </summary>
public sealed class ScheduleService(
    IScheduleRepository scheduleRepository,
    IClassRepository classRepository,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    IValidator<UpdateSessionInput> updateSessionInputValidator,
    IValidator<UpdatePatternInput> updatePatternInputValidator,
    IValidator<ConvertToRecurringInput> convertToRecurringInputValidator,
    ICurrentUser currentUser,
    IValidator<CreateScheduleInput> createScheduleValidator,
    ILogger<ScheduleService> logger) : IScheduleService
{
    private const string InvalidSessionIdCode = "Schedule.Session.SessionIdRequired";
    private const string InvalidPatternIdCode = "Schedule.Pattern.PatternIdRequired";
    private const string InvalidStatusCode = "Schedule.Session.InvalidStatus";
    private const string AlreadyRecurringCode = "Schedule.Session.AlreadyRecurring";
    private const string OverlapCode = "Schedule.Session.Overlap";
    private const string PatternUpdatedCancellationReason = "Lịch lặp đã được cập nhật.";
    private const int PatternMaxWeeksCap = 26;
    private const int PatternDefaultOccurrenceCap = 50;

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
            throw new BadRequestException("ClassId is required.", "Schedule.CalendarConfig.ClassIdRequired");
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

        await EnsureSessionParticipantAsync(user, session.Class, cancellationToken);

        logger.LogInformation(
            "Schedule session loaded; RequestedByUserId={RequestedByUserId}, SessionId={SessionId}, ClassId={ClassId}",
            user.UserId,
            session.SessionId,
            session.ClassId);

        return MapSessionDetail(session);
    }

    public async Task<SessionDetailDto> UpdateSessionAsync(
        Guid sessionId,
        UpdateSessionInput input,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionId(sessionId);
        await updateSessionInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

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
                "Only scheduled sessions can be edited.",
                InvalidStatusCode);
        }

        var classEntity = session.Class;

        ScheduleTimeRangeConstraints.EnsureValidTimeRange(
            input.StartDateTime,
            input.EndDateTime);

        if (await scheduleRepository.HasTeacherOverlapAsync(
                classEntity.TeacherId,
                session.SessionId,
                input.StartDateTime,
                input.EndDateTime,
                cancellationToken))
        {
            throw new ConflictException(
                "The teacher already has another session during this time.",
                OverlapCode);
        }

        session.StartDateTime = input.StartDateTime;
        session.EndDateTime = input.EndDateTime;
        session.Location = NormalizeNullable(input.Location);
        session.MeetingLink = NormalizeNullable(input.MeetingLink);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Schedule session updated; UpdatedByUserId={UpdatedByUserId}, SessionId={SessionId}, ClassId={ClassId}, " +
            "StartDateTime={StartDateTime}, EndDateTime={EndDateTime}",
            user.UserId,
            session.SessionId,
            session.ClassId,
            session.StartDateTime,
            session.EndDateTime);

        return MapSessionDetail(session);
    }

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
            DateTime.UtcNow,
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
        var pattern = await scheduleRepository.GetPatternWithClassAsync(patternId, cancellationToken)
            ?? throw new NotFoundException(nameof(SchedulePattern), patternId);

        EnsureTeacherOwnsPatternClass(user, pattern);

        var classEntity = pattern.Class;

        var effectiveFrom = AsUtcDate(
            (input.EffectiveFrom ?? VietnamDateTime.ToLocalDateTime(DateTime.UtcNow)).Date);
        var requestedStartDate = input.StartDate is null ? (DateTime?)null : AsUtcDate(input.StartDate.Value);
        var daysChanged = !AreDaysOfWeekEquivalent(pattern.DaysOfWeek, input.DaysOfWeek);
        var startDateChanged = requestedStartDate.HasValue && requestedStartDate.Value != pattern.StartDate.Date;
        var closeAndReplace = daysChanged || startDateChanged;

        var generationStart = AsUtcDate(
            closeAndReplace
                ? (requestedStartDate ?? effectiveFrom)
                : (pattern.StartDate.Date > effectiveFrom ? pattern.StartDate.Date : effectiveFrom));

        TeachingTimeParser.TryParse(input.StartTime, out var startTime);
        TeachingTimeParser.TryParse(input.EndTime, out var endTime);
        var sampleStart = DateTime.SpecifyKind(generationStart.Add(startTime.ToTimeSpan()), DateTimeKind.Utc);
        var sampleEnd = DateTime.SpecifyKind(generationStart.Add(endTime.ToTimeSpan()), DateTimeKind.Utc);
        ScheduleTimeRangeConstraints.EnsureValidTimeRange(sampleStart, sampleEnd);

        var occurrences = GeneratePatternOccurrences(new GeneratePatternOccurrencesInput(
            input.DaysOfWeek,
            input.StartTime,
            input.EndTime,
            generationStart,
            input.RepeatType,
            input.Occurrences,
            input.EndDate));

        var existingSessions = await scheduleRepository.GetSessionsByPatternIdAsync(patternId, cancellationToken);
        var plan = ReconcileSessions(existingSessions, occurrences, effectiveFrom);

        await EnsureNoTeacherOverlapAsync(
            classEntity.TeacherId,
            plan,
            cancellationToken);

        Guid activePatternId;
        Guid? closedPatternId = null;
        var location = NormalizeNullable(input.Location);
        var meetingLink = NormalizeNullable(input.MeetingLink);
        var storedRepeatType = RepeatEndTypeNormalizer.ToStored(input.RepeatType);
        var patternEndDate = AsUtcDate(input.EndDate);

        if (closeAndReplace)
        {
            pattern.EndDate = AsUtcDate(effectiveFrom.AddDays(-1));
            var newPattern = new SchedulePattern
            {
                PatternId = Guid.NewGuid(),
                ClassId = pattern.ClassId,
                DaysOfWeek = FormatDaysOfWeek(input.DaysOfWeek),
                StartTime = TeachingTimeParser.ToApiString(startTime),
                EndTime = TeachingTimeParser.ToApiString(endTime),
                StartDate = generationStart,
                EndDate = patternEndDate,
                RepeatEndType = storedRepeatType,
                Occurrences = input.Occurrences
            };
            scheduleRepository.AddPattern(newPattern);
            activePatternId = newPattern.PatternId;
            closedPatternId = pattern.PatternId;
            ApplyReconcile(plan, pattern.ClassId, newPattern.PatternId, location, meetingLink);
        }
        else
        {
            pattern.DaysOfWeek = FormatDaysOfWeek(input.DaysOfWeek);
            pattern.StartTime = TeachingTimeParser.ToApiString(startTime);
            pattern.EndTime = TeachingTimeParser.ToApiString(endTime);
            pattern.RepeatEndType = storedRepeatType;
            pattern.Occurrences = input.Occurrences;
            pattern.EndDate = patternEndDate;
            activePatternId = pattern.PatternId;
            ApplyReconcile(plan, pattern.ClassId, pattern.PatternId, location, meetingLink);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Schedule pattern updated; UpdatedByUserId={UpdatedByUserId}, PatternId={PatternId}, ClosedPatternId={ClosedPatternId}, " +
            "KeptCount={KeptCount}, UpdatedCount={UpdatedCount}, CreatedCount={CreatedCount}, CancelledCount={CancelledCount}",
            user.UserId,
            activePatternId,
            closedPatternId,
            plan.Keep.Count,
            plan.Update.Count,
            plan.Create.Count,
            plan.Cancel.Count);

        return new UpdatePatternResultDto(
            activePatternId,
            closedPatternId,
            plan.Keep.Count,
            plan.Update.Count,
            plan.Create.Count,
            plan.Cancel.Count,
            "Cập nhật lịch lặp thành công.");
    }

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
                "Only scheduled sessions can be converted to a recurring pattern.",
                InvalidStatusCode);
        }

        if (session.PatternId is not null)
        {
            throw new BadRequestException(
                "Session already belongs to a recurring pattern.",
                AlreadyRecurringCode);
        }

        var generationStart = AsUtcDate(input.StartDate);
        TeachingTimeParser.TryParse(input.StartTime, out var startTime);
        TeachingTimeParser.TryParse(input.EndTime, out var endTime);
        var sampleStart = DateTime.SpecifyKind(generationStart.Add(startTime.ToTimeSpan()), DateTimeKind.Utc);
        var sampleEnd = DateTime.SpecifyKind(generationStart.Add(endTime.ToTimeSpan()), DateTimeKind.Utc);
        ScheduleTimeRangeConstraints.EnsureValidTimeRange(sampleStart, sampleEnd);

        var occurrences = GeneratePatternOccurrences(new GeneratePatternOccurrencesInput(
            input.DaysOfWeek,
            input.StartTime,
            input.EndTime,
            generationStart,
            input.RepeatType,
            input.Occurrences,
            input.EndDate));

        var sourceDate = session.StartDateTime.Date;
        var sameDayOccurrence = occurrences.FirstOrDefault(occurrence => occurrence.Date.Date == sourceDate);
        DateTime sourceStart;
        DateTime sourceEnd;
        if (sameDayOccurrence is not null)
        {
            sourceStart = sameDayOccurrence.StartDateTime;
            sourceEnd = sameDayOccurrence.EndDateTime;
        }
        else
        {
            sourceStart = DateTime.SpecifyKind(sourceDate.Add(startTime.ToTimeSpan()), DateTimeKind.Utc);
            sourceEnd = DateTime.SpecifyKind(sourceDate.Add(endTime.ToTimeSpan()), DateTimeKind.Utc);
            ScheduleTimeRangeConstraints.EnsureValidTimeRange(sourceStart, sourceEnd);
        }

        var createOccurrences = occurrences
            .Where(occurrence => occurrence.Date.Date != sourceDate)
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
                    "The teacher already has another session during this time.",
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
                        "The teacher already has another session during this time.",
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
            throw new BadRequestException("EndDate must be greater than or equal to StartDate.", "Schedule.InvalidDateRange");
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
                throw new ForbiddenException("You do not have access to this class.");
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
                TimeDisplay: $"{s.StartDateTime:HH:mm} - {s.EndDateTime:HH:mm}",
                IsOnline: isOnline,
                LocationDisplay: locationDisplay,
                Location: s.Location,
                MeetingLink: s.MeetingLink,
                Status: s.Status,
                IsFocused: isFocused,
                IsMuted: isMuted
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
                IsFocused: false))
            .ToList();
    }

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
            throw new ForbiddenException("Only the teacher who owns this class can create schedules.");
        }

        if (!input.IsRecurring)
        {
            return await CreateSingleScheduleAsync(input, cancellationToken);
        }

        return await CreateRecurringScheduleAsync(input, cancellationToken);
    }

    #region Recurring edit

    private async Task EnsureNoTeacherOverlapAsync(
        Guid teacherId,
        ReconcileSessionPlan plan,
        CancellationToken cancellationToken)
    {
        var excludedIds = plan.Cancel.Select(session => session.SessionId)
            .Concat(plan.Update.Select(item => item.Session.SessionId))
            .ToHashSet();

        var pendingSlots = plan.Update
            .Select(item => (item.Occurrence.StartDateTime, item.Occurrence.EndDateTime))
            .Concat(plan.Create.Select(occurrence => (occurrence.StartDateTime, occurrence.EndDateTime)))
            .ToList();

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
                    "The teacher already has another session during this time.",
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
                        "The teacher already has another session during this time.",
                        OverlapCode);
                }
            }
        }
    }

    private void ApplyReconcile(
        ReconcileSessionPlan plan,
        Guid classId,
        Guid activePatternId,
        string? location,
        string? meetingLink)
    {
        foreach (var session in plan.Cancel)
        {
            session.Status = SessionStatus.Cancelled.ToString();
            session.CancellationReason = PatternUpdatedCancellationReason;
        }

        foreach (var item in plan.Update)
        {
            item.Session.StartDateTime = item.Occurrence.StartDateTime;
            item.Session.EndDateTime = item.Occurrence.EndDateTime;
            if (location is not null)
            {
                item.Session.Location = location;
            }

            if (meetingLink is not null)
            {
                item.Session.MeetingLink = meetingLink;
            }
        }

        if (plan.Create.Count == 0)
        {
            return;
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
    }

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

        var startDate = input.StartDate.Date;
        var mode = RepeatEndTypeNormalizer.Normalize(input.RepeatEndType);
        var maxEndDate = input.EndDate?.Date ?? startDate.AddMonths(6);
        var targetOccurrences = input.Occurrences ?? PatternDefaultOccurrenceCap;
        var isUntilDate = mode == RepeatEndType.UntilDate;
        var isOccurrences = mode is RepeatEndType.AfterOccurrences;

        var occurrences = new List<ScheduleOccurrence>();
        var currentDate = startDate;
        var weekCount = 0;

        while (weekCount < PatternMaxWeeksCap && currentDate <= maxEndDate)
        {
            var weekStartDate = currentDate;

            foreach (var dayOfWeek in input.DaysOfWeek.Distinct())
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

                var startDateTime = DateTime.SpecifyKind(sessionDate.Add(startTime.ToTimeSpan()), DateTimeKind.Utc);
                var endDateTime = DateTime.SpecifyKind(sessionDate.Add(endTime.ToTimeSpan()), DateTimeKind.Utc);
                occurrences.Add(new ScheduleOccurrence(sessionDate, startDateTime, endDateTime));
            }

            if (isOccurrences && occurrences.Count >= targetOccurrences)
            {
                break;
            }

            currentDate = currentDate.AddDays(7);
            weekCount++;
        }

        return occurrences;
    }

    private static ReconcileSessionPlan ReconcileSessions(
        IReadOnlyList<ClassSession> existingSessions,
        IReadOnlyList<ScheduleOccurrence> occurrences,
        DateTime effectiveFrom)
    {
        var effectiveDate = effectiveFrom.Date;
        var occurrenceByDate = occurrences
            .Where(occurrence => occurrence.Date.Date >= effectiveDate)
            .GroupBy(occurrence => occurrence.Date.Date)
            .ToDictionary(group => group.Key, group => group.First());

        var keep = new List<ClassSession>();
        var update = new List<ReconcileSessionUpdate>();
        var cancel = new List<ClassSession>();
        var matchedDates = new HashSet<DateTime>();

        foreach (var session in existingSessions)
        {
            var sessionDate = session.StartDateTime.Date;
            if (sessionDate < effectiveDate || IsProtectedSession(session))
            {
                keep.Add(session);
                if (occurrenceByDate.ContainsKey(sessionDate))
                {
                    matchedDates.Add(sessionDate);
                }

                continue;
            }

            if (IsScheduledSession(session) && occurrenceByDate.TryGetValue(sessionDate, out var occurrence))
            {
                update.Add(new ReconcileSessionUpdate(session, occurrence));
                matchedDates.Add(sessionDate);
                continue;
            }

            if (IsScheduledSession(session))
            {
                cancel.Add(session);
                continue;
            }

            keep.Add(session);
        }

        var create = occurrenceByDate
            .Where(pair => !matchedDates.Contains(pair.Key))
            .Select(pair => pair.Value)
            .OrderBy(occurrence => occurrence.StartDateTime)
            .ToList();

        return new ReconcileSessionPlan(keep, update, cancel, create);
    }

    private static bool IsProtectedSession(ClassSession session)
    {
        if (string.Equals(session.Status, SessionStatus.Completed.ToString(), StringComparison.Ordinal) ||
            string.Equals(session.Status, SessionStatus.Cancelled.ToString(), StringComparison.Ordinal))
        {
            return true;
        }

        var lesson = session.Lesson;
        if (lesson is null)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(lesson.Title) ||
            !string.IsNullOrWhiteSpace(lesson.ContentSummary) ||
            !string.IsNullOrWhiteSpace(lesson.TeacherNote))
        {
            return true;
        }

        if (lesson.Attendances.Any(attendance => !attendance.IsDeleted) ||
            lesson.LearningMaterials.Any(material => !material.IsDeleted) ||
            lesson.Assignments.Any(assignment => !assignment.IsDeleted))
        {
            return true;
        }

        return false;
    }

    private static bool IsScheduledSession(ClassSession session)
        => string.Equals(session.Status, SessionStatus.Scheduled.ToString(), StringComparison.Ordinal);

    private static bool AreDaysOfWeekEquivalent(string? stored, IReadOnlyList<DayOfWeek> incoming)
    {
        var left = ParseDaysOfWeek(stored).ToHashSet();
        var right = incoming.Distinct().ToHashSet();
        return left.SetEquals(right);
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

    #region Create schedule

    private async Task<CreateScheduleResultDto> CreateSingleScheduleAsync(
        CreateScheduleInput input,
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

                var startDateTime = DateTime.SpecifyKind(targetDate.Add(startTime.ToTimeSpan()), DateTimeKind.Utc);
                var endDateTime = DateTime.SpecifyKind(targetDate.Add(endTime.ToTimeSpan()), DateTimeKind.Utc);

                var isConflicting = await scheduleRepository.HasConflictingSessionAsync(
                    input.ClassId,
                    startDateTime,
                    endDateTime,
                    excludeSessionId: null,
                    cancellationToken);

                if (isConflicting)
                {
                    logger.LogWarning(
                        "Schedule conflict detected for ClassId={ClassId}, Start={Start}, End={End}",
                        input.ClassId,
                        startDateTime,
                        endDateTime);
                    throw new BadRequestException(
                        $"Buổi học bị trùng khung giờ! Đã có buổi học từ {startDateTime:HH:mm} đến {endDateTime:HH:mm} ngày {startDateTime:dd/MM/yyyy}.",
                        "ScheduleConflict");
                }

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

        await scheduleRepository.AddSessionsAsync(sessionsToCreate, cancellationToken);

        logger.LogInformation(
            "Single schedule sessions created; ClassId={ClassId}, CreatedCount={Count}",
            input.ClassId,
            sessionsToCreate.Count);

        return new CreateScheduleResultDto(
            sessionsToCreate.Count,
            PatternId: null,
            Message: "Tạo lịch học thành công!");
    }

    private async Task<CreateScheduleResultDto> CreateRecurringScheduleAsync(
        CreateScheduleInput input,
        CancellationToken cancellationToken)
    {
        var pattern = new SchedulePattern
        {
            PatternId = Guid.NewGuid(),
            ClassId = input.ClassId,
            DaysOfWeek = string.Join(",", input.DailySchedules.Select(d => d.DayOfWeek.ToString())),
            StartTime = input.DailySchedules.FirstOrDefault()?.TimeSlots.FirstOrDefault()?.StartTime ?? "00:00",
            EndTime = input.DailySchedules.FirstOrDefault()?.TimeSlots.FirstOrDefault()?.EndTime ?? "00:00",
            StartDate = input.StartDate.Date,
            EndDate = input.EndDate?.Date,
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

                    var startDateTime = DateTime.SpecifyKind(sessionDate.Add(startTime.ToTimeSpan()), DateTimeKind.Utc);
                    var endDateTime = DateTime.SpecifyKind(sessionDate.Add(endTime.ToTimeSpan()), DateTimeKind.Utc);

                    var isConflicting = await scheduleRepository.HasConflictingSessionAsync(
                        input.ClassId,
                        startDateTime,
                        endDateTime,
                        excludeSessionId: null,
                        cancellationToken);

                    if (isConflicting)
                    {
                        logger.LogWarning(
                            "Recurring schedule conflict detected for ClassId={ClassId}, Start={Start}, End={End}",
                            input.ClassId,
                            startDateTime,
                            endDateTime);
                        throw new BadRequestException(
                            $"Buổi học bị trùng khung giờ! Đã có buổi học vào ngày {startDateTime:dd/MM/yyyy} từ {startDateTime:HH:mm} đến {endDateTime:HH:mm}.",
                            "ScheduleConflict");
                    }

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

        await scheduleRepository.AddPatternAsync(pattern, cancellationToken);
        await scheduleRepository.AddSessionsAsync(sessionsToCreate, cancellationToken);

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

    #endregion

    #region Shared helpers

    /// <summary>
    /// Teacher who owns the class, or an Active enrolled student.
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
        throw new ForbiddenException("You do not have access to this class.");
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
        throw new ForbiddenException("You do not have access to this session.");
    }

    private static void EnsureTeacherOwnsSessionClass(User user, ClassSession session)
    {
        if (user.TeacherProfile is null ||
            session.Class.TeacherId != user.TeacherProfile.TeacherId)
        {
            throw new ForbiddenException("Only the teacher who owns this class can edit the session.");
        }
    }

    private static void EnsureTeacherOwnsPatternClass(User user, SchedulePattern pattern)
    {
        if (user.TeacherProfile is null ||
            pattern.Class.TeacherId != user.TeacherProfile.TeacherId)
        {
            throw new ForbiddenException("Only the teacher who owns this class can edit the schedule pattern.");
        }
    }

    private static void EnsurePatternId(Guid patternId)
    {
        if (patternId == Guid.Empty)
        {
            throw new BadRequestException("PatternId is required.", InvalidPatternIdCode);
        }
    }

    private static void EnsureSessionId(Guid sessionId)
    {
        if (sessionId == Guid.Empty)
        {
            throw new BadRequestException("SessionId is required.", InvalidSessionIdCode);
        }
    }

    private static SessionDetailDto MapSessionDetail(ClassSession session)
        => new(
            session.SessionId,
            session.ClassId,
            session.Class.ClassName,
            session.Class.Subject.SubjectName,
            session.PatternId,
            session.StartDateTime,
            session.EndDateTime,
            session.Status,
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
                    session.Lesson.TeacherNote));

    private static string? NormalizeNullable(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DateTime AsUtcDate(DateTime value)
        => DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);

    private static DateTime? AsUtcDate(DateTime? value)
        => value is null ? null : AsUtcDate(value.Value);

    #endregion
}
