using Microsoft.EntityFrameworkCore;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Domain.Entities.Schedules;

namespace TuteClass.Infrastructure.Repositories;
public sealed partial class ScheduleRepository
{
    public Task<ClassSession?> GetAttendanceSessionAsync(Guid id, CancellationToken ct) => _context.ClassSessions
        .Include(x => x.Class).Include(x => x.Lesson!).ThenInclude(x => x.Attendances)
        .Include(x => x.Lesson!).ThenInclude(x => x.AttendanceStudents).ThenInclude(x => x.Student).ThenInclude(x => x.User)
        .AsSplitQuery().SingleOrDefaultAsync(x => x.SessionId == id, ct);
    public Task<List<AttendanceStudentDto>> GetActiveAttendanceStudentsAsync(Guid classId, DateTime now, CancellationToken ct) =>
        _context.ClassStudents.Where(x => x.ClassId == classId && x.Status == "Active" && x.JoinedAt <= now)
        .OrderBy(x => x.Student.User.FullName)
        .Select(x => new AttendanceStudentDto(x.StudentId, x.Student.User.FullName, null, null, null)).ToListAsync(ct);
    public Task<bool> IsAttendanceStudentEnrolledAsync(Guid classId, Guid studentId, CancellationToken ct) =>
        _context.ClassStudents.AnyAsync(x => x.ClassId == classId && x.StudentId == studentId && x.Status == "Active", ct);
    public void AddAttendanceChange(AttendanceChange change) => _context.Set<AttendanceChange>().Add(change);
    public void AddAttendance(TuteClass.Domain.Entities.Schedules.Attendance attendance) => _context.Attendances.Add(attendance);
    public void AddAttendanceLesson(Lesson lesson) => _context.Lessons.Add(lesson);
    public async Task<Dictionary<Guid, string>> GetAttendanceStatusesForStudentAsync(
        IReadOnlyList<Guid> sessionIds,
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        if (sessionIds.Count == 0)
        {
            return [];
        }

        return await _context.Attendances
            .AsNoTracking()
            .Where(attendance =>
                !attendance.IsDeleted &&
                attendance.StudentId == studentId &&
                sessionIds.Contains(attendance.Lesson.SessionId))
            .Select(attendance => new { attendance.Lesson.SessionId, attendance.Status })
            .ToDictionaryAsync(row => row.SessionId, row => row.Status, cancellationToken);
    }

    public async Task<T> WithAttendanceSessionLockAsync<T>(Guid id, Func<Task<T>> action, CancellationToken ct)
    {
        await using var tx = await _context.Database.BeginTransactionAsync(ct);
        // Serialize first saves and subsequent writes before loading the tracked aggregate.
        await _context.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "ClassSessions" WHERE "SessionId" = {id} FOR UPDATE""", ct);
        var result = await action();
        await tx.CommitAsync(ct);
        return result;
    }
}
