using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class ExamImportJobRepository(ApplicationDbContext context) : IExamImportJobRepository
{
    public async Task AddAsync(ExamImportJob job, CancellationToken cancellationToken = default)
    {
        await context.ExamImportJobs.AddAsync(job, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<ExamImportJob?> GetByIdAsync(
        Guid jobId,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default)
    {
        var query = context.ExamImportJobs.AsQueryable();

        if (asNoTracking)
        {
            query = query.AsNoTracking();
        }

        return await query.FirstOrDefaultAsync(j => j.JobId == jobId, cancellationToken);
    }

    public async Task<IReadOnlyList<ExamImportJob>> GetByTeacherIdAsync(
        Guid teacherId,
        ExamImportStatus? status = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = context.ExamImportJobs
            .AsNoTracking()
            .Where(j => j.TeacherId == teacherId);

        if (status.HasValue)
        {
            query = query.Where(j => j.Status == status.Value);
        }

        return await query
            .OrderByDescending(j => j.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
    }

    public async Task UpdateAsync(ExamImportJob job, CancellationToken cancellationToken = default)
    {
        context.ExamImportJobs.Update(job);
        await context.SaveChangesAsync(cancellationToken);
    }
}
