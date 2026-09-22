using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.IRepository;

public interface IAssignmentRepository
{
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

    Task AddStudentAnswerAttachmentAsync(
        StudentAnswerAttachment attachment,
        CancellationToken cancellationToken = default);

    Task<bool> HasAttemptsAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default);

    Task<Assignment?> GetAssignmentForTeacherGradingAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default);

    Task<AttemptAnswerAnnotation?> GetAttemptAnswerAnnotationAsync(
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default);

    Task AddAttemptAnswerAnnotationAsync(
        AttemptAnswerAnnotation annotation,
        CancellationToken cancellationToken = default);

    void UpdateAttemptAnswerAnnotation(AttemptAnswerAnnotation annotation);
}
