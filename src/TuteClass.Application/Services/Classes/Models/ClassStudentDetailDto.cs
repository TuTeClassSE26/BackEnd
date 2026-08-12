namespace TuteClass.Application.Services.Classes.Models;

public sealed record GetClassStudentDetailInput(Guid ClassId, Guid StudentId);

public sealed record ClassStudentDetailDto(
    Guid ClassId,
    string ClassName,
    string GradeLevel,
    Guid StudentId,
    string FullName,
    string Email,
    string? Phone,
    string? AvatarUrl,
    string EnrollmentStatus,
    DateTime JoinedAt,
    ClassStudentProfileDto Profile,
    ClassStudentDetailSummaryDto Summary,
    ClassStudentDetailTabsDto Tabs);

public sealed record ClassStudentProfileDto(
    DateTime? DateOfBirth,
    string? SchoolName,
    string? ParentName,
    string? ParentPhone);

public sealed record ClassStudentDetailSummaryDto(
    AvailabilityStubDto Score,
    AvailabilityStubDto Attendance,
    AvailabilityStubDto Rank);

public sealed record ClassStudentDetailTabsDto(
    AvailabilityStubDto Overview,
    AvailabilityStubDto Progress,
    AvailabilityStubDto Homework,
    AvailabilityStubDto Messages,
    AvailabilityStubDto Notes,
    AvailabilityStubDto Tuition);
