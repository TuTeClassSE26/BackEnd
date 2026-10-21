using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;

namespace TuteClass.Application.IRepository;

public interface IStemVisualRepository
{
    Task<List<ReviewQuestionIdentity>> GetIdentitiesForJobAsync(Guid jobId, CancellationToken ct);
    Task<List<string>> GetGenerationHashesAsync(Guid jobId, CancellationToken ct);
    Task<ReviewQuestionIdentity?> FindIdentityAsync(Guid jobId, Guid questionId, CancellationToken ct);
    Task<List<VisualCandidate>> GetCandidatesForQuestionAsync(Guid questionId, CancellationToken ct);
    Task<VisualOperation?> FindOperationByIdempotencyKeyAsync(string key, CancellationToken ct);
    Task<VisualOperation?> FindOperationAsync(Guid operationId, CancellationToken ct);
    Task<ProcessedEvent?> FindProcessedEventAsync(string eventId, CancellationToken ct);
    Task<ReviewQuestionIdentity> GetIdentityAsync(Guid questionId, CancellationToken ct);
    Task<ReviewQuestionRevision> GetRevisionAsync(int questionVersion, Guid questionId, CancellationToken ct);
    Task<ExamImportJob?> FindJobAsync(Guid jobId, CancellationToken ct);
    Task<List<VisualOperation>> GetOperationsForQuestionAsync(Guid questionId, CancellationToken ct);
    Task<List<VisualCandidate>> GetCandidatesForOperationsAsync(IReadOnlyList<Guid> operationIds, CancellationToken ct);
    Task<ExamImportJob> GetJobAsync(Guid jobId, CancellationToken ct);
    Task<Guid> GetTeacherUserIdAsync(Guid teacherId, CancellationToken ct);
    Task<bool> HasSourceOperationAsync(int questionVersion, Guid questionId, Guid sourceId, int sourceVersion, CancellationToken ct);
    Task<VisualOperation?> FindSelectedOperationAsync(int questionVersion, int visualVersion, Guid visualId, Guid questionId, CancellationToken ct);
    Task<VisualCandidate> GetCandidateAsync(Guid operationId, CancellationToken ct);
    Task<VisualCandidate?> FindCandidateAsync(Guid operationId, CancellationToken ct);
    Task<bool> HasRequiredOperationAsync(int questionVersion, Guid questionId, CancellationToken ct);
    Task<List<VisualOperation>> GetOperationsForRevisionAsync(int questionVersion, Guid questionId, CancellationToken ct);
    Task<VisualCandidate?> FindRemovedCandidateAsync(IReadOnlyList<Guid> operationIds, CancellationToken ct);
    Task<VisualOperation> GetPublishedOperationAsync(Guid id, CancellationToken ct);
    Task<VisualCandidate> GetPublishedCandidateAsync(Guid id, CancellationToken ct);
    Task<List<Guid>> GetQuestionIdsForJobAsync(Guid jobId, CancellationToken ct);
    Task<VisualOperation?> FindReservationAsync(Guid questionId, Guid operationId, CancellationToken ct);
    Task<VisualOperation?> FindSelectedSnapshotOperationAsync(int questionVersion, int visualVersion, string snapshotHash, Guid visualId, Guid questionId, CancellationToken ct);
    Task<bool> HasOperationsForJobAsync(Guid jobId, CancellationToken ct);
    Task<VisualOperation> GetOperationAsync(Guid selected, CancellationToken ct);
    void Add(ReviewQuestionIdentity entity);
    void Add(ReviewQuestionRevision entity);
    void Add(VisualOperation entity);
    void Add(VisualCandidate entity);
    void Add(OutboxMessage entity);
    void Add(ProcessedEvent entity);
    void MarkJobModified(ExamImportJob job);
}
