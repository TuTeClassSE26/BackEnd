using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.IRepository;

public interface IAssignmentRepository
{
    Task<AntiCheatPage<TeacherAntiCheatAttemptDto>> GetAntiCheatReportAsync(Guid assignmentId, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    Task<AntiCheatPage<TeacherViolationDto>> GetAttemptViolationsAsync(Guid assignmentId, Guid attemptId, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    Task LockAttemptAsync(Guid attemptId, CancellationToken cancellationToken = default);
    Task LockAttemptStartAsync(Guid assignmentId, Guid studentId, CancellationToken cancellationToken = default);
    Task<ExamViolation?> GetViolationReceiptAsync(Guid attemptId, Guid key, CancellationToken cancellationToken = default);
    Task<ExamViolation?> GetRecentIncidentAsync(Guid attemptId, Guid incidentId, DateTime since, CancellationToken cancellationToken = default);
    Task AddViolationAsync(ExamViolation violation, CancellationToken cancellationToken = default);
    Task AddAssignmentAsync(Assignment assignment, CancellationToken cancellationToken = default);

    Task<Assignment?> GetAssignmentByIdAsync(
        Guid assignmentId,
        bool includeQuestions = false,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default);

    Task<TeacherAssignmentListQueryResult> GetTeacherAssignmentsByClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Published assignments linked to a session and the class-wide submission progress.
    /// </summary>
    Task<SessionAssignmentProgressQueryResult> GetPublishedAssignmentProgressBySessionAsync(
        Guid classId,
        Guid sessionId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Assignment>> GetPublishedExamsForStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Assignment>> GetPublishedExamsForStudentAsync(
        Guid studentId,
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<bool> IsStudentEnrolledInClassAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default);

    Task<AssignmentAttempt?> GetAttemptByIdAsync(
        Guid attemptId,
        bool includeDetails = false,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default);

    Task<AssignmentAttempt?> GetActiveAttemptAsync(
        Guid assignmentId,
        Guid studentId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AssignmentAttempt>> GetAttemptsByAssignmentAndStudentAsync(
        Guid assignmentId,
        Guid studentId,
        CancellationToken cancellationToken = default);

    Task AddAttemptAsync(AssignmentAttempt attempt, CancellationToken cancellationToken = default);

    void UpdateAttempt(AssignmentAttempt attempt);

    Task<StudentAnswer?> GetStudentAnswerAsync(
        Guid attemptId,
        Guid questionId,
        CancellationToken cancellationToken = default);

    Task AddStudentAnswerAsync(StudentAnswer answer, CancellationToken cancellationToken = default);

    void UpdateStudentAnswer(StudentAnswer answer);
}
