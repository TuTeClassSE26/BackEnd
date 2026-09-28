using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Schedules.Attendance;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;
public sealed class AttendanceRepository(ApplicationDbContext db) : IAttendanceRepository
{
    public Task<ClassSession?> GetAsync(Guid id, CancellationToken ct) => db.ClassSessions
        .Include(x => x.Class).Include(x => x.Lesson!).ThenInclude(x => x.Attendances)
        .Include(x => x.Lesson!).ThenInclude(x => x.AttendanceStudents).ThenInclude(x => x.Student).ThenInclude(x => x.User)
        .AsSplitQuery().SingleOrDefaultAsync(x => x.SessionId == id, ct);
    public Task<List<AttendanceStudentDto>> GetActiveStudentsAsync(Guid classId, DateTime now, CancellationToken ct) =>
        db.ClassStudents.Where(x => x.ClassId == classId && x.Status == "Active" && x.JoinedAt <= now)
        .OrderBy(x => x.Student.User.FullName)
        .Select(x => new AttendanceStudentDto(x.StudentId, x.Student.User.FullName, null, null, null)).ToListAsync(ct);
    public Task<bool> IsEnrolledAsync(Guid classId, Guid studentId, CancellationToken ct) =>
        db.ClassStudents.AnyAsync(x => x.ClassId == classId && x.StudentId == studentId && x.Status == "Active", ct);
    public void AddChange(AttendanceChange change) => db.Set<AttendanceChange>().Add(change);
    public void AddAttendance(TuteClass.Domain.Entities.Schedules.Attendance attendance) => db.Attendances.Add(attendance);
    public void AddLesson(Lesson lesson) => db.Lessons.Add(lesson);
    public async Task<T> WithSessionLockAsync<T>(Guid id, Func<Task<T>> action, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Serialize first saves and subsequent writes before loading the tracked aggregate.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "ClassSessions" WHERE "SessionId" = {id} FOR UPDATE""", ct);
        var result = await action();
        await tx.CommitAsync(ct);
        return result;
    }
}
