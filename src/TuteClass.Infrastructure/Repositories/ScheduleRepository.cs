using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IScheduleRepository. Put Include/query logic only here.
/// </summary>
public sealed class ScheduleRepository(ApplicationDbContext context) : IScheduleRepository
{
    private readonly ApplicationDbContext _context = context;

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
        => _context.ClassSessions
            .AsNoTracking()
            .AnyAsync(
                session =>
                    session.SessionId != excludedSessionId &&
                    session.Class.TeacherId == teacherId &&
                    session.Status != SessionStatus.Cancelled.ToString() &&
                    startDateTime < session.EndDateTime &&
                    endDateTime > session.StartDateTime,
                cancellationToken);
}
