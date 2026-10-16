using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class StemVisualRepository(ApplicationDbContext db) : IStemVisualRepository
{
    public Task<List<ReviewQuestionIdentity>> GetIdentitiesForJobAsync(Guid jobId, CancellationToken ct)
        => db.Set<ReviewQuestionIdentity>().Where(x => x.AssignmentJobId == jobId).ToListAsync(ct);

    public Task<List<string>> GetGenerationHashesAsync(Guid jobId, CancellationToken ct)
        => db.Set<ReviewQuestionIdentity>().Where(x => x.AssignmentJobId == jobId) .Select(x => x.GenerationHash).Distinct().ToListAsync(ct);

    public Task<ReviewQuestionIdentity?> FindIdentityAsync(Guid jobId, Guid questionId, CancellationToken ct)
        => db.Set<ReviewQuestionIdentity>().SingleOrDefaultAsync(x => x.AssignmentJobId == jobId && x.QuestionId == questionId, ct);

    public Task<List<VisualCandidate>> GetCandidatesForQuestionAsync(Guid questionId, CancellationToken ct)
        => (from c in db.Set<VisualCandidate>() join o in db.Set<VisualOperation>() on c.OperationId equals o.OperationId where o.QuestionId == questionId select c).ToListAsync(ct);

    public Task<VisualOperation?> FindOperationByIdempotencyKeyAsync(string key, CancellationToken ct)
        => db.Set<VisualOperation>().SingleOrDefaultAsync(x => x.IdempotencyKey == key, ct);

    public Task<VisualOperation?> FindOperationAsync(Guid operationId, CancellationToken ct)
        => db.Set<VisualOperation>().SingleOrDefaultAsync(x => x.OperationId == operationId, ct);

    public Task<ProcessedEvent?> FindProcessedEventAsync(string eventId, CancellationToken ct)
        => db.ProcessedEvents.SingleOrDefaultAsync(x => x.EventId == eventId, ct);

    public Task<ReviewQuestionIdentity> GetIdentityAsync(Guid questionId, CancellationToken ct)
        => db.Set<ReviewQuestionIdentity>().SingleAsync(x => x.QuestionId == questionId, ct);

    public Task<ReviewQuestionRevision> GetRevisionAsync(int questionVersion, Guid questionId, CancellationToken ct)
        => db.Set<ReviewQuestionRevision>().SingleAsync(x => x.QuestionId == questionId && x.QuestionVersion == questionVersion, ct);

    public Task<ExamImportJob?> FindJobAsync(Guid jobId, CancellationToken ct)
        => db.ExamImportJobs.SingleOrDefaultAsync(x => x.JobId == jobId, ct);

    public Task<List<VisualOperation>> GetOperationsForQuestionAsync(Guid questionId, CancellationToken ct)
        => db.Set<VisualOperation>().Where(x => x.QuestionId == questionId).OrderBy(x => x.VisualVersion).ToListAsync(ct);

    public Task<List<VisualCandidate>> GetCandidatesForOperationsAsync(IReadOnlyList<Guid> operationIds, CancellationToken ct)
        => db.Set<VisualCandidate>().Where(c => operationIds.Contains(c.OperationId)).ToListAsync(ct);

    public Task<ExamImportJob> GetJobAsync(Guid jobId, CancellationToken ct)
        => db.ExamImportJobs.SingleAsync(x => x.JobId == jobId, ct);

    public Task<Guid> GetTeacherUserIdAsync(Guid teacherId, CancellationToken ct)
        => db.Set<TeacherProfile>().Where(x => x.TeacherId == teacherId).Select(x => x.UserId).SingleAsync(ct);

    public Task<bool> HasSourceOperationAsync(int questionVersion, Guid questionId, Guid sourceId, int sourceVersion, CancellationToken ct)
        => db.Set<VisualOperation>().AnyAsync(x => x.QuestionId == questionId && x.QuestionVersion == questionVersion && x.VisualId == sourceId && x.VisualVersion == sourceVersion, ct);

    public Task<VisualOperation?> FindSelectedOperationAsync(int questionVersion, int visualVersion, Guid visualId, Guid questionId, CancellationToken ct)
        => db.Set<VisualOperation>().SingleOrDefaultAsync(x => x.QuestionId == questionId && x.VisualId == visualId && x.VisualVersion == visualVersion && x.QuestionVersion == questionVersion, ct);

    public Task<VisualCandidate> GetCandidateAsync(Guid operationId, CancellationToken ct)
        => db.Set<VisualCandidate>().SingleAsync(x => x.OperationId == operationId, ct);

    public Task<VisualCandidate?> FindCandidateAsync(Guid operationId, CancellationToken ct)
        => db.Set<VisualCandidate>().SingleOrDefaultAsync(x => x.OperationId == operationId, ct);

    public Task<bool> HasRequiredOperationAsync(int questionVersion, Guid questionId, CancellationToken ct)
        => db.Set<VisualOperation>().AnyAsync(x => x.QuestionId == questionId && x.QuestionVersion == questionVersion && (x.Policy == "required" || x.Necessity == "required"), ct);

    public Task<List<VisualOperation>> GetOperationsForRevisionAsync(int questionVersion, Guid questionId, CancellationToken ct)
        => db.Set<VisualOperation>().Where(x => x.QuestionId == questionId && x.QuestionVersion == questionVersion).ToListAsync(ct);

    public Task<VisualCandidate?> FindRemovedCandidateAsync(IReadOnlyList<Guid> operationIds, CancellationToken ct)
        => db.Set<VisualCandidate>().Where(x => x.Status == StemVisualStatus.Removed && x.RemovedByUserId != null && operationIds.Contains(x.OperationId)).FirstOrDefaultAsync(ct);

    public Task<VisualOperation> GetPublishedOperationAsync(Guid id, CancellationToken ct)
        => db.Set<VisualOperation>().AsNoTracking().SingleAsync(x => x.OperationId == id, ct);

    public Task<VisualCandidate> GetPublishedCandidateAsync(Guid id, CancellationToken ct)
        => db.Set<VisualCandidate>().AsNoTracking().SingleAsync(x => x.OperationId == id, ct);

    public Task<List<Guid>> GetQuestionIdsForJobAsync(Guid jobId, CancellationToken ct)
        => db.Set<ReviewQuestionIdentity>().Where(x => x.AssignmentJobId == jobId).Select(x => x.QuestionId).ToListAsync(ct);

    public Task<VisualOperation?> FindReservationAsync(Guid questionId, Guid operationId, CancellationToken ct)
        => db.Set<VisualOperation>().SingleOrDefaultAsync(x => x.OperationId == operationId && x.QuestionId == questionId, ct);

    public Task<VisualOperation?> FindSelectedSnapshotOperationAsync(int questionVersion, int visualVersion, string snapshotHash, Guid visualId, Guid questionId, CancellationToken ct)
        => db.Set<VisualOperation>().SingleOrDefaultAsync(x => x.QuestionId == questionId && x.VisualId == visualId && x.VisualVersion == visualVersion && x.QuestionVersion == questionVersion && x.SnapshotHash == snapshotHash, ct);

    public Task<bool> HasOperationsForJobAsync(Guid jobId, CancellationToken ct)
        => db.Set<VisualOperation>().AnyAsync(x => x.AssignmentJobId == jobId, ct);

    public Task<VisualOperation> GetOperationAsync(Guid selected, CancellationToken ct)
        => db.Set<VisualOperation>().SingleAsync(x => x.OperationId == selected, ct);

    public void Add(ReviewQuestionIdentity entity) => db.Add(entity);
    public void Add(ReviewQuestionRevision entity) => db.Add(entity);
    public void Add(VisualOperation entity) => db.Add(entity);
    public void Add(VisualCandidate entity) => db.Add(entity);
    public void Add(OutboxMessage entity) => db.Add(entity);
    public void Add(ProcessedEvent entity) => db.Add(entity);
    public void MarkJobModified(ExamImportJob job) => db.Entry(job).State = EntityState.Modified;
}
