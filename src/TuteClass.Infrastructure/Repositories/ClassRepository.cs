using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IClassRepository. Put Include/query logic only here.
/// </summary>
public sealed class ClassRepository(ApplicationDbContext context) : IClassRepository
{
    private readonly ApplicationDbContext _context = context;

    public async Task AddAsync(ClassEntity classEntity, CancellationToken cancellationToken = default)
    {
        await _context.Classes.AddAsync(classEntity, cancellationToken);
    }

    public async Task<ClassEntity?> GetByIdWithDetailsAsync(Guid classId, CancellationToken cancellationToken = default)
    {
        return await _context.Classes
            .Include(c => c.Subject)
            .Include(c => c.Teacher)
            .Include(c => c.ClassSettings)
            .FirstOrDefaultAsync(c => c.ClassId == classId, cancellationToken);
    }
}
