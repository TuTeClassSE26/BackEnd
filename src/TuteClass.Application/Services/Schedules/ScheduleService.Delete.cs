using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Schedules;

public sealed partial class ScheduleService
{
    private const string CompletedCannotBeDeletedCode = "Schedule.Session.CompletedCannotBeDeleted";
    private const string PastCannotBeDeletedCode = "Schedule.Session.PastCannotBeDeleted";
    private const string AttendanceScheduleLockedCode = "Attendance.ScheduleLocked";
    private const string HasAssignmentsCannotBeDeletedCode = "Schedule.Session.HasAssignments";
    private const string NothingToDeleteCode = "Schedule.Session.NothingToDelete";

    private sealed record DeleteBlock(string Message, string Code);

    private sealed record SessionDeletePlan(
        IReadOnlyList<ClassSession> PatternSessions,
        IReadOnlyList<ClassSession> ToDelete,
        int KeptCount);

    public async Task<DeleteSessionPreviewDto> PreviewDeleteSessionAsync(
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

        EnsureTeacherOwnsSessionForDelete(user, session);

        var utcNow = dateTime.UtcNow;
        var singleBlock = await GetSingleDeleteBlockAsync(session, utcNow, cancellationToken);

        if (session.PatternId is not Guid patternId)
        {
            return new DeleteSessionPreviewDto(
                session.SessionId,
                null,
                singleBlock is null,
                singleBlock?.Message,
                null,
                null);
        }

        var patternSessions = await scheduleRepository.GetSessionsByPatternIdAsync(patternId, cancellationToken);
        var following = await BuildDeletePlanAsync(session, patternSessions, DeleteSessionScope.Following, utcNow, cancellationToken);
        var all = await BuildDeletePlanAsync(session, patternSessions, DeleteSessionScope.All, utcNow, cancellationToken);
        var pattern = session.Pattern
            ?? await scheduleRepository.GetPatternWithClassAsync(patternId, cancellationToken);
        DeleteScopePreviewDto? sameWeekdayPreview = null;
        if (HasMultipleWeekdays(pattern))
        {
            var sameWeekday = await BuildDeletePlanAsync(
                session,
                patternSessions,
                DeleteSessionScope.SameWeekdayFollowing,
                utcNow,
                cancellationToken);
            sameWeekdayPreview = new DeleteScopePreviewDto(sameWeekday.ToDelete.Count, sameWeekday.KeptCount);
        }

        return new DeleteSessionPreviewDto(
            session.SessionId,
            patternId,
            singleBlock is null,
            singleBlock?.Message,
            new DeleteScopePreviewDto(following.ToDelete.Count, following.KeptCount),
            new DeleteScopePreviewDto(all.ToDelete.Count, all.KeptCount),
            sameWeekdayPreview);
    }

    public async Task<DeleteSessionResultDto> DeleteSessionAsync(
        Guid sessionId,
        DeleteSessionScope scope = DeleteSessionScope.Single,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionId(sessionId);

        var user = await GetCurrentUserAsync(cancellationToken);
        var session = await scheduleRepository.GetSessionWithDetailsAsync(
                sessionId,
                asNoTracking: false,
                cancellationToken)
            ?? throw new NotFoundException(nameof(ClassSession), sessionId);

        // Buổi lẻ (không thuộc lịch lặp) luôn chỉ có một phạm vi.
        if (scope == DeleteSessionScope.Single || session.PatternId is null)
        {
            return await DeleteSingleSessionAsync(user, session, cancellationToken);
        }

        return await DeletePatternSessionsAsync(user, session, scope, cancellationToken);
    }

    private async Task<DeleteSessionResultDto> DeleteSingleSessionAsync(
        User user,
        ClassSession session,
        CancellationToken cancellationToken)
    {
        // Giữ thứ tự kiểm tra cũ: quyền sở hữu và điểm danh trước (Conflict), sau đó mới đến trạng thái.
        EnsureTeacherOwnsSessionClass(user, session);

        var block = await GetSingleDeleteBlockAsync(session, dateTime.UtcNow, cancellationToken);
        if (block is not null)
        {
            ThrowDeleteBlock(block);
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

        return new DeleteSessionResultDto(
            session.SessionId,
            "Xóa buổi học thành công.",
            DeletedCount: 1,
            KeptCount: 0,
            DeletedSessionIds: [session.SessionId]);
    }

    private async Task<DeleteSessionResultDto> DeletePatternSessionsAsync(
        User user,
        ClassSession session,
        DeleteSessionScope scope,
        CancellationToken cancellationToken)
    {
        EnsureTeacherOwnsSessionForDelete(user, session);

        var patternId = session.PatternId!.Value;
        var utcNow = dateTime.UtcNow;
        var pattern = session.Pattern
            ?? await scheduleRepository.GetPatternWithClassAsync(patternId, cancellationToken);

        // Lịch lặp chỉ có một thứ: "các buổi cùng thứ từ buổi này" chính là "buổi này và các buổi sau".
        if (scope == DeleteSessionScope.SameWeekdayFollowing && !HasMultipleWeekdays(pattern))
        {
            scope = DeleteSessionScope.Following;
        }

        var patternSessions = await scheduleRepository.GetSessionsByPatternIdAsync(patternId, cancellationToken);
        var plan = await BuildDeletePlanAsync(session, patternSessions, scope, utcNow, cancellationToken);

        if (plan.ToDelete.Count == 0)
        {
            throw new BadRequestException(
                "Không có buổi học nào có thể xóa. Các buổi đã diễn ra, đã điểm danh hoặc có bài tập được giữ lại.",
                NothingToDeleteCode);
        }

        foreach (var item in plan.ToDelete)
        {
            item.IsDeleted = true;
        }

        var deletedIds = plan.ToDelete.Select(item => item.SessionId).ToHashSet();
        var remaining = plan.PatternSessions
            .Where(item => !deletedIds.Contains(item.SessionId))
            .ToList();
        var weekday = LocalSessionDate(session).DayOfWeek;
        if (pattern is not null)
        {
            if (scope == DeleteSessionScope.SameWeekdayFollowing)
            {
                RemoveWeekdayAfterDelete(pattern, weekday, remaining);
            }
            else
            {
                ClosePatternAfterDelete(pattern, remaining);
            }
        }

        var ordered = plan.ToDelete.OrderBy(item => item.StartDateTime).ToList();
        var className = session.Class.ClassName;
        var studentUserIds = await classRepository.GetActiveStudentUserIdsForClassAsync(
            session.ClassId,
            cancellationToken) ?? [];
        var (title, body) = ordered.Count == 1
            ? ("Buổi học đã bị xóa",
                NotificationEvents.BuildScheduleDeletedBody(className, ordered[0].StartDateTime, ordered[0].EndDateTime))
            : ("Lịch học đã thay đổi",
                scope == DeleteSessionScope.SameWeekdayFollowing
                    ? NotificationEvents.BuildSameWeekdaySchedulesDeletedBody(
                        className,
                        ordered.Count,
                        ordered[0].StartDateTime)
                    : NotificationEvents.BuildSchedulesDeletedBody(
                        className,
                        ordered.Count,
                        ordered[0].StartDateTime,
                        wholeSeries: scope == DeleteSessionScope.All));
        await notificationOutboxWriter.EnqueueAsync(
            NotificationEvents.ScheduleChanged(
                NotificationEventTypes.ScheduleDeleted,
                $"schedule.deleted.{scope.ToString().ToLowerInvariant()}:{patternId:D}:{session.SessionId:D}:{utcNow.Ticks}",
                session.ClassId,
                className,
                studentUserIds,
                title,
                body),
            cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Schedule sessions deleted; DeletedByUserId={DeletedByUserId}, SessionId={SessionId}, PatternId={PatternId}, " +
            "Scope={Scope}, DeletedCount={DeletedCount}, KeptCount={KeptCount}, PatternClosed={PatternClosed}",
            user.UserId,
            session.SessionId,
            patternId,
            scope,
            ordered.Count,
            plan.KeptCount,
            remaining.Count == 0);

        var deletedText = scope == DeleteSessionScope.SameWeekdayFollowing
            ? $"Đã xóa {ordered.Count} buổi học {NotificationEvents.FormatVietnamWeekday(weekday)}."
            : $"Đã xóa {ordered.Count} buổi học.";
        var message = plan.KeptCount > 0
            ? $"{deletedText} Giữ lại {plan.KeptCount} buổi đã diễn ra, đã điểm danh hoặc có bài tập."
            : deletedText;

        return new DeleteSessionResultDto(
            session.SessionId,
            message,
            ordered.Count,
            plan.KeptCount,
            ordered.Select(item => item.SessionId).ToList());
    }

    /// <summary>
    /// Chọn các buổi trong phạm vi và tách thành buổi sẽ xóa / buổi giữ lại.
    /// Giữ lại: buổi đã bắt đầu, đã hoàn thành, đã mở điểm danh, hoặc đã có bài tập gắn vào.
    /// </summary>
    private async Task<SessionDeletePlan> BuildDeletePlanAsync(
        ClassSession selected,
        IReadOnlyList<ClassSession> patternSessions,
        DeleteSessionScope scope,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var selectedWeekday = LocalSessionDate(selected).DayOfWeek;
        var inScope = scope switch
        {
            DeleteSessionScope.Following => patternSessions
                .Where(item => item.StartDateTime >= selected.StartDateTime)
                .ToList(),
            DeleteSessionScope.SameWeekdayFollowing => patternSessions
                .Where(item => item.StartDateTime >= selected.StartDateTime &&
                               LocalSessionDate(item).DayOfWeek == selectedWeekday)
                .ToList(),
            _ => patternSessions.ToList()
        };

        var withAssignments = await GetSessionIdsWithAssignmentsAsync(
            inScope.Select(item => item.SessionId).ToList(),
            cancellationToken);

        var toDelete = inScope
            .Where(item => IsBulkDeletableSession(item, utcNow) && !withAssignments.Contains(item.SessionId))
            .ToList();

        return new SessionDeletePlan(patternSessions, toDelete, inScope.Count - toDelete.Count);
    }

    private static bool IsBulkDeletableSession(ClassSession session, DateTime utcNow)
        => session.StartDateTime > utcNow &&
           !string.Equals(session.Status, SessionStatus.Completed.ToString(), StringComparison.Ordinal) &&
           session.Lesson?.AttendanceOpenedAt is null;

    /// <summary>
    /// Lịch lặp kết thúc ở buổi còn lại cuối cùng; không còn buổi nào thì xóa luôn lịch lặp.
    /// </summary>
    private static void ClosePatternAfterDelete(SchedulePattern pattern, IReadOnlyList<ClassSession> remaining)
    {
        if (remaining.Count == 0)
        {
            pattern.IsDeleted = true;
            return;
        }

        pattern.EndDate = AsUtcDate(remaining.Max(LocalSessionDate));
        if (string.Equals(pattern.RepeatEndType, nameof(RepeatEndType.AfterOccurrences), StringComparison.Ordinal))
        {
            pattern.Occurrences = remaining.Count;
        }
        else
        {
            pattern.RepeatEndType = nameof(RepeatEndType.UntilDate);
            pattern.Occurrences = null;
        }
    }

    /// <summary>
    /// Bỏ một thứ khỏi lịch lặp sau khi xóa các buổi cùng thứ; các thứ khác và ngày kết thúc giữ nguyên.
    /// Không còn buổi nào thì xóa luôn lịch lặp.
    /// </summary>
    private static void RemoveWeekdayAfterDelete(
        SchedulePattern pattern,
        DayOfWeek weekday,
        IReadOnlyList<ClassSession> remaining)
    {
        if (remaining.Count == 0)
        {
            pattern.IsDeleted = true;
            return;
        }

        pattern.DaysOfWeek = FormatDaysOfWeek(
            ParseDaysOfWeek(pattern.DaysOfWeek).Where(day => day != weekday).ToList());
        if (string.Equals(pattern.RepeatEndType, nameof(RepeatEndType.AfterOccurrences), StringComparison.Ordinal))
        {
            pattern.Occurrences = remaining.Count;
        }
    }

    private static bool HasMultipleWeekdays(SchedulePattern? pattern)
        => pattern is not null && ParseDaysOfWeek(pattern.DaysOfWeek).Count >= 2;

    private async Task<DeleteBlock?> GetSingleDeleteBlockAsync(
        ClassSession session,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var effectiveStatus = ResolveEffectiveStatus(session);
        if (string.Equals(effectiveStatus, SessionStatus.Completed.ToString(), StringComparison.Ordinal))
        {
            return new DeleteBlock("Buổi học đã hoàn thành, không thể xóa.", CompletedCannotBeDeletedCode);
        }

        if (!string.Equals(session.Status, SessionStatus.Scheduled.ToString(), StringComparison.Ordinal))
        {
            return new DeleteBlock("Chỉ buổi học đã xếp lịch mới có thể xóa.", InvalidStatusCode);
        }

        if (session.EndDateTime <= utcNow)
        {
            return new DeleteBlock("Buổi học đã qua khung giờ, không thể xóa.", PastCannotBeDeletedCode);
        }

        if (session.Lesson?.AttendanceOpenedAt is not null)
        {
            return new DeleteBlock("Buổi học đã có điểm danh, không thể thay đổi lịch.", AttendanceScheduleLockedCode);
        }

        var withAssignments = await GetSessionIdsWithAssignmentsAsync([session.SessionId], cancellationToken);
        if (withAssignments.Contains(session.SessionId))
        {
            return new DeleteBlock(
                "Buổi học đã có bài tập, không thể xóa. Hãy gỡ bài tập khỏi buổi học trước.",
                HasAssignmentsCannotBeDeletedCode);
        }

        return null;
    }

    private static void ThrowDeleteBlock(DeleteBlock block)
    {
        if (block.Code == AttendanceScheduleLockedCode)
        {
            throw new ConflictException(block.Message, block.Code);
        }

        throw new BadRequestException(block.Message, block.Code);
    }

    private async Task<HashSet<Guid>> GetSessionIdsWithAssignmentsAsync(
        IReadOnlyCollection<Guid> sessionIds,
        CancellationToken cancellationToken)
    {
        if (sessionIds.Count == 0)
        {
            return [];
        }

        var ids = await scheduleRepository.GetSessionIdsWithAssignmentsAsync(sessionIds, cancellationToken);
        return ids is null ? [] : ids.ToHashSet();
    }

    /// <summary>Chỉ kiểm tra quyền sở hữu lớp, không chặn buổi đã điểm danh (buổi đó sẽ được giữ lại).</summary>
    private static void EnsureTeacherOwnsSessionForDelete(User user, ClassSession session)
    {
        if (user.TeacherProfile is null ||
            session.Class.TeacherId != user.TeacherProfile.TeacherId)
        {
            throw new ForbiddenException("Chỉ giáo viên sở hữu lớp học mới có quyền thực hiện thao tác trên buổi học.");
        }
    }
}
