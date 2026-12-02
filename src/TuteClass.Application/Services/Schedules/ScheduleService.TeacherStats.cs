using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Schedules;

public sealed partial class ScheduleService
{
    public async Task<TeacherSessionStatsDto> GetTeacherSessionStatsAsync(
        DateTime startDate,
        DateTime endDate,
        CancellationToken cancellationToken = default)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid userId)
        {
            throw new UnauthorizedException();
        }

        if (endDate <= startDate)
        {
            throw new BadRequestException("Ngày kết thúc phải lớn hơn ngày bắt đầu.", "Schedule.InvalidDateRange");
        }

        var classes = await scheduleRepository.GetTeacherOwnedClassesAsync(userId, cancellationToken);
        var counts = classes.Count == 0
            ? []
            : await scheduleRepository.GetSessionStatusCountsAsync(
                classes.Select(item => item.ClassId).ToList(),
                dateTime.UtcNow,
                startDate,
                endDate,
                cancellationToken);
        var countsByClass = counts.ToLookup(row => row.ClassId);

        var rows = classes
            .Select(item =>
            {
                var classCounts = countsByClass[item.ClassId].ToList();
                var courseTaught = classCounts.Where(IsTaught).Sum(row => row.Count);
                var courseUpcoming = classCounts.Where(IsUpcoming).Sum(row => row.Count);
                var inRange = classCounts.Where(row => row.InRange).ToList();
                var rangeTaught = inRange.Where(IsTaught).Sum(row => row.Count);
                var rangeUpcoming = inRange.Where(IsUpcoming).Sum(row => row.Count);
                return new TeacherClassSessionStatsDto(
                    item.ClassId,
                    item.ClassName,
                    item.Subject?.SubjectName ?? string.Empty,
                    item.Status,
                    CourseTotal: courseTaught + courseUpcoming,
                    CourseTaught: courseTaught,
                    RangeTotal: rangeTaught + rangeUpcoming,
                    RangeTaught: rangeTaught,
                    RangeUpcoming: rangeUpcoming,
                    RangeCancelled: inRange.Where(IsCancelled).Sum(row => row.Count));
            })
            .OrderBy(row => row.Status == ClassStatus.Active.ToString() ? 0 : 1)
            .ThenBy(row => row.ClassName, StringComparer.CurrentCulture)
            .ToList();

        var summary = new TeacherSessionStatsSummaryDto(
            ClassCount: rows.Count,
            ActiveClassCount: CountStatus(rows, ClassStatus.Active),
            CompletedClassCount: CountStatus(rows, ClassStatus.Completed),
            DraftClassCount: CountStatus(rows, ClassStatus.Draft),
            ArchivedClassCount: CountStatus(rows, ClassStatus.Archived),
            RangeTotal: rows.Sum(row => row.RangeTotal),
            RangeTaught: rows.Sum(row => row.RangeTaught),
            RangeUpcoming: rows.Sum(row => row.RangeUpcoming),
            RangeCancelled: rows.Sum(row => row.RangeCancelled));

        return new TeacherSessionStatsDto(new CalendarDateRangeDto(startDate, endDate), summary, rows);
    }

    private static bool IsCancelled(SessionStatusCountRow row)
        => string.Equals(row.Status, SessionStatus.Cancelled.ToString(), StringComparison.Ordinal);

    // Same rule as ResolveEffectiveStatus: a scheduled session that has ended counts as completed.
    private static bool IsTaught(SessionStatusCountRow row)
        => string.Equals(row.Status, SessionStatus.Completed.ToString(), StringComparison.Ordinal)
           || (string.Equals(row.Status, SessionStatus.Scheduled.ToString(), StringComparison.Ordinal) && row.IsPast);

    private static bool IsUpcoming(SessionStatusCountRow row)
        => !IsCancelled(row) && !IsTaught(row);

    private static int CountStatus(IEnumerable<TeacherClassSessionStatsDto> rows, ClassStatus status)
        => rows.Count(row => string.Equals(row.Status, status.ToString(), StringComparison.Ordinal));
}
