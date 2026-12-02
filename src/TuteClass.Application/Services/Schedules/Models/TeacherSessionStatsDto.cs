namespace TuteClass.Application.Services.Schedules.Models;

/// <summary>Raw session count grouped by class, stored status, whether it has ended and whether it starts in the requested range.</summary>
public sealed record SessionStatusCountRow(
    Guid ClassId,
    string Status,
    bool IsPast,
    bool InRange,
    int Count);

public sealed record TeacherSessionStatsDto(
    CalendarDateRangeDto DateRange,
    TeacherSessionStatsSummaryDto Summary,
    List<TeacherClassSessionStatsDto> Classes);

public sealed record TeacherSessionStatsSummaryDto(
    int ClassCount,
    int ActiveClassCount,
    int CompletedClassCount,
    int DraftClassCount,
    int ArchivedClassCount,
    int RangeTotal,
    int RangeTaught,
    int RangeUpcoming,
    int RangeCancelled);

/// <summary>
/// Session statistics of one class. Totals exclude cancelled sessions; a session counts as taught once it has
/// ended without being cancelled. Course values cover the whole class, range values only sessions starting in the range.
/// </summary>
public sealed record TeacherClassSessionStatsDto(
    Guid ClassId,
    string ClassName,
    string SubjectName,
    string Status,
    int CourseTotal,
    int CourseTaught,
    int RangeTotal,
    int RangeTaught,
    int RangeUpcoming,
    int RangeCancelled);
