using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IClassRepository. Put Include/query logic only here.
/// </summary>
public sealed class ClassRepository(ApplicationDbContext context) : IClassRepository
{
    public async Task<IReadOnlyList<ClassStudent>> GetActiveEnrollmentsForStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        var active = ClassStudentStatus.Active.ToString();

        return await context.ClassStudents
            .AsNoTracking()
            .Where(cs => cs.StudentId == studentId && cs.Status == active)
            .Include(cs => cs.Class)
                .ThenInclude(c => c.Subject)
            .Include(cs => cs.Class)
                .ThenInclude(c => c.Teacher)
                    .ThenInclude(t => t.User)
            .OrderBy(cs => cs.JoinedAt)
            .ToListAsync(cancellationToken);
    }
}
