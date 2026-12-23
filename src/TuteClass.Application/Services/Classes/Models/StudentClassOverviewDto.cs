namespace TuteClass.Application.Services.Classes.Models;

public sealed record StudentClassOverviewDto(
    Guid? SelectedClassId,
    IReadOnlyList<StudentEnrolledClassDto> Classes,
    StudentClassOverviewDetailDto? Overview);

public sealed record StudentEnrolledClassDto(
    Guid ClassId,
    string ClassName,
    string SubjectName,
    string GradeLevel,
    string TeacherDisplayName,
    string EnrollmentStatus,
    string ClassStatus,
    string? CancelReason = null);

public sealed record StudentClassOverviewDetailDto(
    Guid ClassId,
    string ClassName,
    string SubjectName,
    string GradeLevel,
    string TeacherDisplayName,
    StudentOverviewKpisDto Kpis,
    IReadOnlyList<object> UpcomingSchedule,
    IReadOnlyList<object> UpcomingAssignments,
    StudentStudyPlanStubDto StudyPlan,
    StudentOverviewModalsStubDto Modals);

public sealed record StudentOverviewKpisDto(
    AvailabilityStubDto Grades,
    AvailabilityStubDto Tuition,
    AvailabilityStubDto NextDueAssignment,
    AvailabilityStubDto NextSession,
    StudentOverviewAttendanceMetricDto Attendance);

public sealed record StudentOverviewAttendanceMetricDto(bool Available, string Value, string Detail);

public sealed record AvailabilityStubDto(bool Available);

public sealed record StudentStudyPlanStubDto(
    bool Available,
    IReadOnlyList<object> Items);

public sealed record StudentOverviewModalsStubDto(
    AvailabilityStubDto Grades,
    AvailabilityStubDto Tuition,
    AvailabilityStubDto Attendance,
    AvailabilityStubDto DueAssignments,
    ScheduleCalendarStubDto ScheduleCalendar);

public sealed record ScheduleCalendarStubDto(
    bool Available,
    IReadOnlyList<object> Events,
    IReadOnlyList<object> Upcoming);
