using TuteClass.Domain.Entities.Schedules;
using TuteClass.Application.Services.Schedules.Attendance;

namespace TuteClass.Application.IRepository;
public interface IAttendanceRepository
{
    Task<ClassSession?> GetAsync(Guid sessionId, CancellationToken ct);
    Task<List<AttendanceStudentDto>> GetActiveStudentsAsync(Guid classId, DateTime now, CancellationToken ct);
    Task<bool> IsEnrolledAsync(Guid classId, Guid studentId, CancellationToken ct);
    void AddChange(AttendanceChange change);
    void AddAttendance(TuteClass.Domain.Entities.Schedules.Attendance attendance);
    void AddLesson(Lesson lesson);
    Task<T> WithSessionLockAsync<T>(Guid sessionId, Func<Task<T>> action, CancellationToken ct);
}
