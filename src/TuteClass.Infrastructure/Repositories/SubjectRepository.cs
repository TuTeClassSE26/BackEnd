using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for ISubjectRepository. Put Include/query logic only here.
/// </summary>
public sealed class SubjectRepository(ApplicationDbContext context) : ISubjectRepository
{
    private readonly ApplicationDbContext _context = context;

    public async Task<IReadOnlyList<Subject>> GetAllActiveAsync(
        CancellationToken cancellationToken = default)
    {
        return await _context.Subjects
            .AsNoTracking()
            .Where(subject => subject.Status == SubjectStatus.Active.ToString())
            .OrderBy(subject => subject.SubjectName)
            .ThenBy(subject => subject.SubjectId)
            .ToListAsync(cancellationToken);
    }

    public async Task<Subject?> GetByIdAsync(Guid subjectId, CancellationToken cancellationToken = default)
    {
        return await _context.Subjects
            .FirstOrDefaultAsync(s => s.SubjectId == subjectId, cancellationToken);
    }

    public async Task<Subject?> GetByNormalizedNameAsync(string normalizedName, CancellationToken cancellationToken = default)
    {
        return await _context.Subjects
            .FirstOrDefaultAsync(s => s.NormalizedName == normalizedName, cancellationToken);
    }

    public async Task<(IReadOnlyList<Subject> Subjects, int TotalCount)> GetPagedSubjectsAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Subject> query = _context.Subjects
            .AsNoTracking()
            .Include(s => s.Classes)
            .Include(s => s.TeacherSubjects);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(sub => sub.SubjectName.ToLower().Contains(s) || sub.NormalizedName.ToLower().Contains(s));
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim().ToLower();
            query = query.Where(sub => sub.Status.ToLower() == st);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var subjects = await query
            .OrderBy(s => s.SubjectName)
            .ThenBy(s => s.SubjectId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (subjects, totalCount);
    }

    public async Task<int> CountClassesAsync(Guid subjectId, CancellationToken cancellationToken = default)
    {
        return await _context.Classes.CountAsync(c => c.SubjectId == subjectId, cancellationToken);
    }

    public void Add(Subject subject) => _context.Subjects.Add(subject);

    public async Task<(IReadOnlyList<SubjectRequest> Requests, int TotalCount)> GetSubjectRequestsAsync(
        int page,
        int pageSize,
        string? status,
        CancellationToken cancellationToken = default)
    {
        IQueryable<SubjectRequest> query = _context.SubjectRequests
            .AsNoTracking()
            .Include(r => r.RequestedByTeacher)
                .ThenInclude(t => t.User)
            .Include(r => r.ReviewedByAdmin);

        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim().ToLower();
            query = query.Where(r => r.Status.ToLower() == st);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var requests = await query
            .OrderByDescending(r => r.CreatedAt)
            .ThenBy(r => r.SubjectRequestId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (requests, totalCount);
    }

    public async Task<SubjectRequest?> GetSubjectRequestByIdAsync(Guid requestId, CancellationToken cancellationToken = default)
    {
        return await _context.SubjectRequests
            .FirstOrDefaultAsync(r => r.SubjectRequestId == requestId, cancellationToken);
    }

    public async Task<int> CountSubjectRequestsAsync(string status, CancellationToken cancellationToken = default)
    {
        return await _context.SubjectRequests.CountAsync(r => r.Status == status, cancellationToken);
    }

    public async Task<bool> HasPendingSubjectRequestAsync(
        Guid teacherId,
        string normalizedName,
        CancellationToken cancellationToken = default)
    {
        var pending = nameof(SubjectRequestStatus.Pending);
        return await _context.SubjectRequests.AnyAsync(
            r => r.RequestedByTeacherId == teacherId && r.NormalizedName == normalizedName && r.Status == pending,
            cancellationToken);
    }

    public void AddSubjectRequest(SubjectRequest request) => _context.SubjectRequests.Add(request);
}
