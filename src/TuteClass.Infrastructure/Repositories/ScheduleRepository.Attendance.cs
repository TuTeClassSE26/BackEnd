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
    public Task<List<Guid>> GetCompletedSessionsWithoutAttendanceAsync(DateTime now, int limit, CancellationToken ct) =>
        _context.ClassSessions.AsNoTracking()
            .Where(x => !x.IsDeleted && x.Status != "Cancelled" && x.EndDateTime <= now
                && (x.Lesson == null || (x.Lesson.AttendanceOpenedAt == null && !x.Lesson.Attendances.Any())))
            .OrderBy(x => x.EndDateTime).ThenBy(x => x.SessionId)
            .Select(x => x.SessionId).Take(limit).ToListAsync(ct);
    public async Task<List<AttendanceStudentDto>> GetAttendanceStudentsAtSessionAsync(Guid classId, DateTime start, DateTime end, CancellationToken ct)
    {
        var students = await _context.ClassStudents.IgnoreQueryFilters()
            .Where(x => x.ClassId == classId && (x.Status == "Active" || x.Status == "Left" || x.Status == "Removed")
                && x.JoinedAt <= start
                && (x.Status == "Active" ? (!x.IsDeleted || x.DeletedAt >= end)
                    : (x.UpdatedAt ?? x.JoinedAt) >= end))
            .Select(x => new AttendanceStudentDto(x.StudentId, x.Student.User.FullName, null, null, null))
            .ToListAsync(ct);
        return students.DistinctBy(x => x.StudentId)
            .OrderBy(x => x.FullName).ThenBy(x => x.StudentId).ToList();
    }
    public Task<bool> IsAttendanceStudentEnrolledAsync(Guid classId, Guid studentId, CancellationToken ct) =>
        _context.ClassStudents.AnyAsync(x => x.ClassId == classId && x.StudentId == studentId && x.Status == "Active", ct);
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

    public async Task<AbsenceStatsDto> GetAbsenceStatsAsync(
        Guid classId,
        IReadOnlyCollection<Guid> studentIds,
        CancellationToken ct)
    {
        var totalSessions = await _context.ClassSessions.AsNoTracking()
            .CountAsync(x => x.ClassId == classId && !x.IsDeleted && x.Status != "Cancelled", ct);
        var absentCounts = await _context.Attendances.AsNoTracking()
            .Where(x => studentIds.Contains(x.StudentId) && x.Status == "Absent"
                && x.Lesson.Session.ClassId == classId && !x.Lesson.Session.IsDeleted && x.Lesson.Session.Status != "Cancelled")
            .GroupBy(x => x.StudentId)
            .Select(g => new { StudentId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.StudentId, x => x.Count, ct);
        var students = await _context.ClassStudents.AsNoTracking()
            .Where(x => x.ClassId == classId && x.Status == "Active" && studentIds.Contains(x.StudentId))
            .Select(x => new { x.ClassStudentId, x.StudentId, x.Student.UserId, x.Student.User.FullName })
            .ToListAsync(ct);
        return new AbsenceStatsDto(
            totalSessions,
            students
                .DistinctBy(x => x.StudentId)
                .Select(x => new StudentAbsenceDto(
                    x.ClassStudentId, x.StudentId, x.UserId, x.FullName,
                    absentCounts.GetValueOrDefault(x.StudentId)))
                .ToList());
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
