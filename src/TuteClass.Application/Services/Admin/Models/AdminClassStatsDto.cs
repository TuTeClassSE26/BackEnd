namespace TuteClass.Application.Services.Admin.Models;

/// <summary>Một lớp ở dạng gọn, chỉ đủ để tổng hợp thống kê.</summary>
public sealed record AdminClassStatRow(
    Guid ClassId,
    Guid TeacherId,
    string? SubjectName,
    string GradeLevel,
    string Status,
    int StudentCount,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

/// <summary>Số liệu của một tháng. <c>Completed</c>/<c>Cancelled</c> tính theo tháng đổi trạng thái (UpdatedAt).</summary>
public sealed record AdminClassMonthStatDto(
    int Month,
    int Opened,
    int Completed,
    int Cancelled,
    int ActiveAtEnd);

public sealed record AdminClassSubjectStatDto(
    string SubjectName,
    IReadOnlyList<int> OpenedByMonth,
    int Total);

public sealed record AdminClassGradeStatDto(string GradeLevel, int Count, int StudentCount);

public sealed record AdminClassStatsDto(
    int Year,
    IReadOnlyList<int> AvailableYears,
    IReadOnlyList<AdminClassMonthStatDto> Months,
    IReadOnlyList<AdminClassMonthStatDto> PreviousYearMonths,
    IReadOnlyList<AdminClassSubjectStatDto> Subjects,
    IReadOnlyList<AdminClassGradeStatDto> Grades,
    double AverageStudentsPerClass,
    int TeacherCount);
