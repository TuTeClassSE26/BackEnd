using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Classes;

/// <summary>
/// Classes use cases. Extend this class — do not create a duplicate service.
/// </summary>
public sealed class ClassService(
    IClassRepository classRepository,
    IUserRepository userRepository,
    ICurrentUser currentUser,
    ILogger<ClassService> logger) : IClassService
{
    public async Task<StudentClassOverviewDto> GetStudentClassOverviewAsync(
        GetStudentClassOverviewInput input,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId(currentUser);

        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException("User", userId);

        if (user.StudentProfile is null)
        {
            throw new ForbiddenException("Only students can view the student class overview.");
        }

        var studentId = user.StudentProfile.StudentId;
        var enrollments = await classRepository.GetActiveEnrollmentsForStudentAsync(studentId, cancellationToken);

        if (enrollments.Count == 0)
        {
            logger.LogInformation("Student {StudentId} has no active class enrollments.", studentId);
            return new StudentClassOverviewDto(
                SelectedClassId: null,
                Classes: [],
                Overview: null);
        }

        ClassStudent selected;
        if (input.ClassId is Guid classId)
        {
            selected = enrollments.FirstOrDefault(e => e.ClassId == classId)
                ?? throw new NotFoundException("Class enrollment", classId);
        }
        else
        {
            selected = enrollments[0];
        }

        var classDtos = enrollments.Select(MapEnrollment).ToList();
        var overview = MapOverview(selected);

        return new StudentClassOverviewDto(
            SelectedClassId: selected.ClassId,
            Classes: classDtos,
            Overview: overview);
    }

    private static StudentEnrolledClassDto MapEnrollment(ClassStudent enrollment)
    {
        var cls = enrollment.Class;
        return new StudentEnrolledClassDto(
            ClassId: cls.ClassId,
            ClassName: cls.ClassName,
            SubjectName: cls.Subject.SubjectName,
            GradeLevel: cls.GradeLevel,
            TeacherDisplayName: cls.Teacher.User.FullName,
            EnrollmentStatus: ClassStudentStatus.Active.ToString());
    }

    private static StudentClassOverviewDetailDto MapOverview(ClassStudent enrollment)
    {
        var cls = enrollment.Class;
        var unavailable = new AvailabilityStubDto(Available: false);

        return new StudentClassOverviewDetailDto(
            ClassId: cls.ClassId,
            ClassName: cls.ClassName,
            SubjectName: cls.Subject.SubjectName,
            GradeLevel: cls.GradeLevel,
            TeacherDisplayName: cls.Teacher.User.FullName,
            Kpis: new StudentOverviewKpisDto(
                Grades: unavailable,
                Tuition: unavailable,
                NextDueAssignment: unavailable,
                NextSession: unavailable,
                Attendance: unavailable),
            UpcomingSchedule: [],
            UpcomingAssignments: [],
            StudyPlan: new StudentStudyPlanStubDto(Available: false, Items: []),
            Modals: new StudentOverviewModalsStubDto(
                Grades: unavailable,
                Tuition: unavailable,
                Attendance: unavailable,
                DueAssignments: unavailable,
                ScheduleCalendar: new ScheduleCalendarStubDto(
                    Available: false,
                    Events: [],
                    Upcoming: [])));
    }

    private static Guid RequireUserId(ICurrentUser currentUser)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        return currentUser.UserId.Value;
    }
}
