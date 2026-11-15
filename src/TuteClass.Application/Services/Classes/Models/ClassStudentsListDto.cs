namespace TuteClass.Application.Services.Classes.Models;

public sealed record GetClassStudentsInput(
    Guid ClassId,
    string? Q,
    string? Status,
    int Page,
    int PageSize);

public sealed record ClassStudentsListDto(
    Guid ClassId,
    string ClassName,
    ClassStudentsSummaryDto Summary,
    IReadOnlyList<ClassStudentListItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record ClassStudentsSummaryDto(
    int TotalStudents,
    int ActiveCount,
    int InactiveCount,
    AvailabilityStubDto AvgAttendance,
    AvailabilityStubDto AvgScore);

public sealed record ClassStudentListItemDto(
    Guid StudentId,
    string FullName,
    string Email,
    string? AvatarUrl,
    string EnrollmentStatus,
    DateTime JoinedAt,
    ClassStudentListMetricsDto Metrics,
    decimal? AverageScore = null,
    string? AcademicLevel = null,
    IReadOnlyList<string>? AttentionReasons = null,
    bool HasNote = false,
    string? Phone = null);

public sealed record ClassStudentListMetricsDto(
    AvailabilityStubDto Attendance,
    ClassStudentAttendanceCountsDto AttendanceCounts,
    AvailabilityStubDto Score,
    AvailabilityStubDto Homework,
    AvailabilityStubDto Fee,
    AvailabilityStubDto Insight);

public sealed record ClassStudentAttendanceCountsDto(int PresentSessions, int CompletedSessions);
