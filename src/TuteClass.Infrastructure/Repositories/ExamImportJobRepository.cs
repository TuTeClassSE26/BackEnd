using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class ExamImportJobRepository(ApplicationDbContext context) : IExamImportJobRepository
{
    public async Task AddAsync(ExamImportJob job, CancellationToken cancellationToken = default)
    {
        await context.ExamImportJobs.AddAsync(job, cancellationToken);
    }

    public async Task<ExamImportJob?> GetByIdAsync(
        Guid jobId,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default)
    {
        var query = context.ExamImportJobs
            .Include(j => j.Subject)
            .AsQueryable();

        if (asNoTracking)
        {
            query = query.AsNoTracking();
        }

        return await query.FirstOrDefaultAsync(j => j.JobId == jobId, cancellationToken);
    }

    public async Task<ExamImportJob?> GetByAssignmentIdAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default)
    {
        if (assignmentId == Guid.Empty)
        {
            return null;
        }

        return await context.ExamImportJobs
            .AsNoTracking()
            .Where(job => !job.IsDeleted && job.AssignmentId == assignmentId)
            .OrderByDescending(job => job.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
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

    public async Task<IReadOnlyList<ExamImportJob>> GetDraftsByClassIdAsync(
        Guid classId,
        Guid teacherId,
        CancellationToken cancellationToken = default)
    {
        var sessionIdsInClass = await context.ClassSessions
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(session => session.ClassId == classId)
            .Select(session => session.SessionId)
            .ToListAsync(cancellationToken);

        if (sessionIdsInClass.Count == 0)
        {
            return [];
        }

        return await context.ExamImportJobs
            .AsNoTracking()
            .Include(job => job.Session)
                .ThenInclude(session => session!.Lesson)
            .Where(job =>
                !job.IsDeleted &&
                job.TeacherId == teacherId &&
                sessionIdsInClass.Contains(job.SessionId) &&
                (job.Status == ExamImportStatus.ReviewRequired ||
                 job.Status == ExamImportStatus.Verified))
            .OrderByDescending(job => job.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public void Update(ExamImportJob job)
    {
        context.ExamImportJobs.Update(job);
    }

    public async Task<IReadOnlyList<ExamImportQuestionCorrection>> GetCorrectionsByJobIdAsync(
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        return await context.ExamImportQuestionCorrections
            .AsNoTracking()
            .Where(c => c.JobId == jobId)
            .OrderBy(c => c.OrderIndex)
            .ToListAsync(cancellationToken);
    }

    public async Task<ExamImportQuestionCorrection?> GetCorrectionAsync(
        Guid jobId,
        Guid questionId,
        CancellationToken cancellationToken = default)
    {
        return await context.ExamImportQuestionCorrections
            .FirstOrDefaultAsync(c => c.JobId == jobId && c.QuestionId == questionId, cancellationToken);
    }

    public async Task AddCorrectionAsync(
        ExamImportQuestionCorrection correction,
        CancellationToken cancellationToken = default)
    {
        await context.ExamImportQuestionCorrections.AddAsync(correction, cancellationToken);
    }

    public void UpdateCorrection(ExamImportQuestionCorrection correction)
    {
        context.ExamImportQuestionCorrections.Update(correction);
    }

    public async Task AddQuestionAiEditAsync(
        ExamImportQuestionAiEdit edit,
        CancellationToken cancellationToken = default)
    {
        await context.ExamImportQuestionAiEdits.AddAsync(edit, cancellationToken);
    }

    public async Task<ExamImportQuestionAiEdit?> GetQuestionAiEditAsync(
        Guid jobId,
        Guid editId,
        CancellationToken cancellationToken = default)
    {
        return await context.ExamImportQuestionAiEdits
            .FirstOrDefaultAsync(edit => edit.JobId == jobId && edit.EditId == editId, cancellationToken);
    }

    public void UpdateQuestionAiEdit(ExamImportQuestionAiEdit edit)
    {
        context.ExamImportQuestionAiEdits.Update(edit);
    }
}
