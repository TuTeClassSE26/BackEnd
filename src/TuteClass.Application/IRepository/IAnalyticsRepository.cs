using TuteClass.Domain.Entities.Analytics;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Curriculum;

namespace TuteClass.Application.IRepository;

/// <summary>
/// Persistence port for Analytics. Add query/command methods here — do not create a duplicate repository interface.
/// </summary>
public interface IAnalyticsRepository
{
    Task<IReadOnlyList<AssignmentAttempt>> GetGradedAttemptsForStudentClassAsync(
        Guid studentId,
        Guid classId,
        DateTime? fromUtc,
        DateTime? toUtcExclusive,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, IReadOnlyList<AssignmentAttempt>>> GetGradedAttemptsForClassStudentsAsync(
        Guid classId,
        IReadOnlyCollection<Guid> studentIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, CurriculumNode>> GetCurriculumNodesByIdsAsync(
        IReadOnlyCollection<Guid> nodeIds,
        CancellationToken cancellationToken = default);

    Task<StudentAssessmentComment?> GetAssessmentCommentAsync(
        Guid studentId,
        Guid subjectId,
        CancellationToken cancellationToken = default);

    Task AddAssessmentCommentAsync(
        StudentAssessmentComment comment,
        CancellationToken cancellationToken = default);

    void UpdateAssessmentComment(StudentAssessmentComment comment);

    Task<StudentAssessmentInsightCache?> GetInsightCacheAsync(
        Guid studentId,
        Guid classId,
        Guid subjectId,
        DateTime? fromUtc,
        DateTime? toUtcExclusive,
        string timezone,
        string visibilityPolicy,
        string insightScope,
        string? targetId,
        string dataFingerprint,
        string generationConfigVersion,
        CancellationToken cancellationToken = default);

    Task AddInsightCacheAsync(
        StudentAssessmentInsightCache cache,
        CancellationToken cancellationToken = default);

    void UpdateInsightCache(StudentAssessmentInsightCache cache);

    /// <summary>
    /// Most recently generated insight row for a student/class/scope, regardless of date range or
    /// data fingerprint. Used so a saved review stays visible after the popup is reopened.
    /// </summary>
    Task<StudentAssessmentInsightCache?> GetLatestInsightCacheAsync(
        Guid studentId,
        Guid classId,
        Guid subjectId,
        string insightScope,
        string? targetId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Active students of active classes (or of one class when <paramref name="classId"/> is set),
    /// for the monthly / class-wide AI review.
    /// </summary>
    Task<IReadOnlyList<InsightRefreshTarget>> GetInsightRefreshTargetsAsync(
        Guid? classId = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StudentClassNote>> GetStudentClassNotesAsync(
        Guid classId,
        Guid studentId,
        string? q,
        CancellationToken cancellationToken = default);

    Task<IReadOnlySet<Guid>> GetStudentIdsWithNotesAsync(
        Guid classId,
        IReadOnlyCollection<Guid> studentIds,
        CancellationToken cancellationToken = default);

    Task<StudentClassNote?> GetStudentClassNoteAsync(
        Guid classId,
        Guid studentId,
        Guid noteId,
        CancellationToken cancellationToken = default);

    Task AddStudentClassNoteAsync(StudentClassNote note, CancellationToken cancellationToken = default);

    void UpdateStudentClassNote(StudentClassNote note);

    void RemoveStudentClassNote(StudentClassNote note);
}

/// <summary>One active enrollment that the monthly AI review job may refresh.</summary>
public sealed record InsightRefreshTarget(Guid ClassId, Guid StudentId, Guid SubjectId, Guid TeacherId, DateTime JoinedAt);
