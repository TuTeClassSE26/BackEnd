namespace TuteClass.Application.Services.Assignments.Models;

public sealed record StudentDashboardDto(
    Guid? ClassId,
    string Range,
    int ClassCount,
    IReadOnlyList<StudentDashboardClassOptionDto> Classes,
    StudentDashboardAttendanceDto Attendance,
    StudentDashboardAttendanceDto AttendanceAll,
    IReadOnlyList<StudentDashboardClassAttendanceDto> AttendanceByClass,
    IReadOnlyList<StudentDashboardScoreMonthDto> ScoreMonths,
    IReadOnlyList<StudentDashboardScoreRowDto> Scores,
    decimal? AverageScore,
    decimal? PreviousAverageScore,
    int VisibleScoreCount);

public sealed record StudentDashboardClassOptionDto(Guid ClassId, string ClassName);

public sealed record StudentDashboardAttendanceDto(
    int PresentSessions,
    int CompletedSessions,
    int AbsentSessions,
    int TotalSessions);

public sealed record StudentDashboardClassAttendanceDto(
    Guid ClassId,
    string ClassName,
    int PresentSessions,
    int CompletedSessions,
    int AbsentSessions,
    int TotalSessions,
    IReadOnlyList<StudentDashboardSessionDto> Sessions);

/// <summary>One session of the class in the selected range. Status: Present | Absent | Upcoming | Unmarked | Cancelled.</summary>
public sealed record StudentDashboardSessionDto(
    Guid SessionId,
    DateTime StartDateTime,
    DateTime EndDateTime,
    string Status,
    string? LessonTitle);

public sealed record StudentDashboardScoreMonthDto(string Label, decimal? AverageScore);

public sealed record StudentDashboardScoreRowDto(string Title, string ClassName, decimal Score, string Month, Guid AttemptId, Guid ClassId);
