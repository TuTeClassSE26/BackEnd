using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class CurriculumRepository(ApplicationDbContext context) : ICurriculumRepository
{
    public async Task<IReadOnlyList<TextbookSeries>> ListSeriesForOfferingAsync(
        Guid subjectId,
        string gradeLevel,
        CancellationToken cancellationToken = default)
    {
        var seriesIds = await context.CurriculumNodes
            .AsNoTracking()
            .Where(node => node.SubjectId == subjectId && node.GradeLevel == gradeLevel)
            .Select(node => node.TextbookSeriesId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return await context.TextbookSeries
            .AsNoTracking()
            .Where(series => seriesIds.Contains(series.TextbookSeriesId))
            .OrderBy(series => series.SortOrder)
            .ThenBy(series => series.Name)
            .ToListAsync(cancellationToken);
    }

    public Task<TextbookSeries?> GetSeriesAsync(Guid textbookSeriesId, CancellationToken cancellationToken = default)
        => context.TextbookSeries
            .AsNoTracking()
            .FirstOrDefaultAsync(series => series.TextbookSeriesId == textbookSeriesId, cancellationToken);

    public async Task<IReadOnlyList<CurriculumNode>> ListNodesAsync(
        Guid subjectId,
        string gradeLevel,
        Guid textbookSeriesId,
        CancellationToken cancellationToken = default)
    {
        return await context.CurriculumNodes
            .AsNoTracking()
            .Where(node =>
                node.SubjectId == subjectId
                && node.GradeLevel == gradeLevel
                && node.TextbookSeriesId == textbookSeriesId)
            .OrderBy(node => node.SortOrder)
            .ThenBy(node => node.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CurriculumNode>> ListByIdsAsync(
        IReadOnlyCollection<Guid> nodeIds,
        CancellationToken cancellationToken = default)
    {
        if (nodeIds.Count == 0)
        {
            return [];
        }

        return await context.CurriculumNodes
            .AsNoTracking()
            .Where(node => nodeIds.Contains(node.CurriculumNodeId))
            .ToListAsync(cancellationToken);
    }
}
