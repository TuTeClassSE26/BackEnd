using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IScheduleRepository. Put Include/query logic only here.
/// </summary>
public sealed partial class ScheduleRepository(ApplicationDbContext context,
    TuteClass.Application.Common.Interfaces.ICurrentUser? currentUser = null) : IScheduleRepository
{
    private readonly ApplicationDbContext _context = context;
    public Task<bool> HasAttendanceAccessAsync(Guid sessionId, Guid studentId, CancellationToken ct) =>
        _context.Set<LessonAttendanceStudent>().AnyAsync(x => x.Lesson.SessionId == sessionId && x.StudentId == studentId, ct);

    public async Task<ClassSession?> GetSessionWithDetailsAsync(
        Guid sessionId,
        bool asNoTracking,
        CancellationToken cancellationToken = default)
    {
        IQueryable<ClassSession> query = _context.ClassSessions
            .Include(session => session.Class)
                .ThenInclude(classEntity => classEntity.Subject)
            .Include(session => session.Class)
                .ThenInclude(classEntity => classEntity.Teacher)
            .Include(session => session.Class)
                .ThenInclude(classEntity => classEntity.ClassSettings)
            .Include(session => session.Pattern)
            .Include(session => session.Lesson);

        if (asNoTracking)
        {
            query = query.AsNoTracking();
        }

        return await query.SingleOrDefaultAsync(
            session => session.SessionId == sessionId,
            cancellationToken);
    }

    public Task<bool> HasTeacherOverlapAsync(
        Guid teacherId,
        Guid excludedSessionId,
        DateTime startDateTime,
        DateTime endDateTime,
        CancellationToken cancellationToken = default)
        => HasTeacherOverlapAsync(
            teacherId,
            [excludedSessionId],
            startDateTime,
            endDateTime,
            cancellationToken);

    public Task<bool> HasTeacherOverlapAsync(
        Guid teacherId,
        IReadOnlyCollection<Guid> excludedSessionIds,
        DateTime startDateTime,
        DateTime endDateTime,
        CancellationToken cancellationToken = default)
        => _context.ClassSessions
            .AsNoTracking()
            .AnyAsync(
                session =>
                    !excludedSessionIds.Contains(session.SessionId) &&
                    session.Class.TeacherId == teacherId &&
                    startDateTime < session.EndDateTime &&
                    endDateTime > session.StartDateTime,
                cancellationToken);

    public Task<List<ClassSession>> GetActiveSessionsInClassRangeAsync(
        Guid classId,
        DateTime rangeStart,
        DateTime rangeEnd,
        CancellationToken cancellationToken = default)
        => _context.ClassSessions
            .Where(session =>
                session.ClassId == classId &&
                session.StartDateTime >= rangeStart &&
                session.StartDateTime <= rangeEnd)
            .OrderBy(session => session.StartDateTime)
            .ThenBy(session => session.SessionId)
            .ToListAsync(cancellationToken);

    public Task<SchedulePattern?> GetPatternWithClassAsync(
        Guid patternId,
        CancellationToken cancellationToken = default)
        => _context.SchedulePatterns
            .Include(pattern => pattern.Class)
                .ThenInclude(classEntity => classEntity.Subject)
            .Include(pattern => pattern.Class)
                .ThenInclude(classEntity => classEntity.Teacher)
            .Include(pattern => pattern.Class)
                .ThenInclude(classEntity => classEntity.ClassSettings)
            .SingleOrDefaultAsync(pattern => pattern.PatternId == patternId, cancellationToken);

    public async Task<List<Guid>> GetSessionIdsWithAssignmentsAsync(
        IReadOnlyCollection<Guid> sessionIds,
        CancellationToken cancellationToken = default)
    {
        if (sessionIds.Count == 0)
        {
            return [];
        }

        var ids = sessionIds.ToList();
        var direct = await _context.Assignments
            .Where(assignment => assignment.SessionId != null && ids.Contains(assignment.SessionId.Value))
            .Select(assignment => assignment.SessionId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
        var viaLesson = await _context.Assignments
            .Where(assignment => assignment.LessonId != null && ids.Contains(assignment.Lesson!.SessionId))
            .Select(assignment => assignment.Lesson!.SessionId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return direct.Union(viaLesson).ToList();
    }

    public Task<List<ClassSession>> GetSessionsByPatternIdAsync(
        Guid patternId,
        CancellationToken cancellationToken = default)
        => _context.ClassSessions
            .Include(session => session.Lesson)
                .ThenInclude(lesson => lesson!.Attendances)
            .Include(session => session.Lesson)
                .ThenInclude(lesson => lesson!.LearningMaterials)
            .Include(session => session.Lesson)
                .ThenInclude(lesson => lesson!.Assignments)
            .Where(session => session.PatternId == patternId)
            .OrderBy(session => session.StartDateTime)
            .ToListAsync(cancellationToken);

    public async Task<ClassSession?> GetRepresentativeSessionForPatternAsync(
        Guid patternId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var scheduled = SessionStatus.Scheduled.ToString();

        var upcoming = await _context.ClassSessions
            .AsNoTracking()
            .Where(session =>
                session.PatternId == patternId &&
                session.Status == scheduled &&
                session.StartDateTime >= utcNow)
            .OrderBy(session => session.StartDateTime)
            .FirstOrDefaultAsync(cancellationToken);

        if (upcoming is not null)
        {
            return upcoming;
        }

        return await _context.ClassSessions
            .AsNoTracking()
            .Where(session =>
                session.PatternId == patternId &&
                session.Status == scheduled)
            .OrderByDescending(session => session.StartDateTime)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public void AddPattern(SchedulePattern pattern)
        => _context.SchedulePatterns.Add(pattern);

    public void AddSessions(IEnumerable<ClassSession> sessions)
        => _context.ClassSessions.AddRange(sessions);

    public async Task<List<ClassEntity>> GetUserAccessibleClassesAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var activeStatus = ClassStudentStatus.Active.ToString();

        return await _context.Classes
            .AsNoTracking()
            .Include(c => c.Subject)
            .Where(c => c.Teacher.UserId == userId ||
                        c.ClassStudents.Any(cs => cs.Student.UserId == userId && cs.Status == activeStatus && !cs.IsDeleted) ||
                        _context.Set<LessonAttendanceStudent>().Any(r => r.Lesson.Session.ClassId == c.ClassId && r.Student.UserId == userId))
            .OrderBy(c => c.ClassName)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<ClassEntity>> GetTeacherOwnedClassesAsync(
        Guid teacherUserId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Classes
            .AsNoTracking()
            .Include(c => c.Subject)
            .Where(c => c.Teacher.UserId == teacherUserId && !c.IsDeleted)
            .OrderBy(c => c.ClassName)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<SessionStatusCountRow>> GetSessionStatusCountsAsync(
        IReadOnlyCollection<Guid> classIds,
        DateTime nowUtc,
        DateTime rangeStart,
        DateTime rangeEnd,
        CancellationToken cancellationToken = default)
    {
        if (classIds.Count == 0)
        {
            return [];
        }

        var ids = classIds.ToList();
        var groups = await _context.ClassSessions
            .AsNoTracking()
            .Where(s => ids.Contains(s.ClassId) && !s.IsDeleted)
            .GroupBy(s => new
            {
                s.ClassId,
                s.Status,
                IsPast = s.EndDateTime <= nowUtc,
                InRange = s.StartDateTime >= rangeStart && s.StartDateTime < rangeEnd,
            })
            .Select(g => new { g.Key.ClassId, g.Key.Status, g.Key.IsPast, g.Key.InRange, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return groups
            .Select(g => new SessionStatusCountRow(g.ClassId, g.Status, g.IsPast, g.InRange, g.Count))
            .ToList();
    }

    public async Task<List<ClassSession>> GetSessionsForCalendarAsync(
        List<Guid> classIds,
        DateTime startDate,
        DateTime endDate,
        CancellationToken cancellationToken = default)
    {
        if (classIds.Count == 0)
        {
            return [];
        }

        return await _context.ClassSessions
            .AsNoTracking()
            .Include(s => s.Class)
                .ThenInclude(c => c.Subject)
            .Where(s => classIds.Contains(s.ClassId) &&
                        !s.IsDeleted &&
                        s.StartDateTime < endDate &&
                        s.EndDateTime > startDate)
            .Where(s => currentUser == null || s.Class.Teacher.UserId == currentUser.UserId ||
                s.Class.ClassStudents.Any(cs => cs.Student.UserId == currentUser.UserId && cs.Status == "Active") ||
                _context.Set<LessonAttendanceStudent>().Any(r => r.Lesson.SessionId == s.SessionId && r.Student.UserId == currentUser.UserId))
            .OrderBy(s => s.StartDateTime)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> HasConflictingSessionAsync(
        Guid classId,
        DateTime startDateTime,
        DateTime endDateTime,
        Guid? excludeSessionId = null,
        CancellationToken cancellationToken = default)
    {
        return await _context.ClassSessions
            .AsNoTracking()
            .AnyAsync(s => s.ClassId == classId &&
                           !s.IsDeleted &&
                           s.StartDateTime < endDateTime &&
                           s.EndDateTime > startDateTime &&
                           (!excludeSessionId.HasValue || s.SessionId != excludeSessionId.Value),
                      cancellationToken);
    }

    public async Task AddSessionsAsync(
        IEnumerable<ClassSession> sessions,
        CancellationToken cancellationToken = default)
    {
        await _context.ClassSessions.AddRangeAsync(sessions, cancellationToken);
    }

    public async Task AddPatternAsync(
        SchedulePattern pattern,
        CancellationToken cancellationToken = default)
    {
        await _context.SchedulePatterns.AddAsync(pattern, cancellationToken);
    }
}

