using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.IRepository;

public interface IAssignmentRepository
{
    Task<AssignmentQuestion?> FindTeacherReferenceQuestionAsync(Guid attachmentId, CancellationToken cancellationToken = default);
    Task<bool> CompareExchangeTeacherReferenceAsync(Guid questionId, string? expected, string value, CancellationToken cancellationToken = default);
    Task<Assignment?> GetAssignmentByRubricIdAsync(Guid rubricId, CancellationToken cancellationToken = default);
    Task<bool> HaveAllStudentsSubmittedAsync(Guid assignmentId, Guid classId, CancellationToken cancellationToken = default);
    Task LockAssignmentBankAsync(Guid teacherId, CancellationToken cancellationToken = default);
    Task<List<AssignmentFolder>> GetBankFoldersAsync(Guid teacherId, CancellationToken cancellationToken = default);
    Task<AssignmentFolder?> GetBankFolderAsync(Guid folderId, CancellationToken cancellationToken = default);
    Task AddBankFolderAsync(AssignmentFolder folder, CancellationToken cancellationToken = default);
    Task<Assignment?> GetBankAssignmentAsync(Guid assignmentId, CancellationToken cancellationToken = default);
    Task<AssignmentBankPage> GetBankPageAsync(Guid teacherId, Guid? folderId, string? search, int page, int pageSize,
        (Guid SubjectId, string GradeLevel)? classScope = null, CancellationToken cancellationToken = default);
    Task<Dictionary<Guid, int>> GetBankFolderCountsAsync(Guid teacherId, CancellationToken cancellationToken = default);
    Task<List<Assignment>> GetAssignmentsInBankFoldersAsync(Guid teacherId, IReadOnlyCollection<Guid> folderIds, CancellationToken cancellationToken = default);
    /// <summary>No tracking: the assignment with its live questions (options, topics) and attachments.</summary>
    Task<Assignment?> GetBankSourceWithContentAsync(Guid assignmentId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<BankReuseDto>> GetBankReusesAsync(Guid sourceAssignmentId, CancellationToken cancellationToken = default);
    /// <summary>Not-deleted classes of the teacher on the subject and grade, with their scheduled sessions starting in the window.</summary>
    Task<IReadOnlyList<BankReuseTargetDto>> GetBankReuseTargetsAsync(Guid teacherId, Guid subjectId, string gradeLevel,
        Guid originalClassId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);
    Task<(string? ClassName, Guid SubjectId, string GradeLevel)?> GetClassFactsAsync(Guid classId, CancellationToken cancellationToken = default);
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

    /// <summary>
    /// Draft owned by the teacher when every stored question id belongs to that one draft.
    /// </summary>
    Task<Assignment?> FindTeacherDraftOwningQuestionIdsAsync(
        Guid teacherId,
        IReadOnlyCollection<Guid> questionIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Question ids that already occupy AssignmentQuestions, including soft-deleted rows.
    /// </summary>
    Task<IReadOnlySet<Guid>> GetTakenQuestionIdsAsync(
        IReadOnlyCollection<Guid> questionIds,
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

    Task<IReadOnlyList<AssignmentAttempt>> GetAttemptsByAssignmentIdAsync(
        Guid assignmentId,
        bool includeDetails = false,
        CancellationToken cancellationToken = default);

    Task AddAttemptAsync(AssignmentAttempt attempt, CancellationToken cancellationToken = default);

    void UpdateAttempt(AssignmentAttempt attempt);

    Task<StudentAnswer?> GetStudentAnswerAsync(
        Guid attemptId,
        Guid questionId,
        CancellationToken cancellationToken = default);

    Task AddStudentAnswerAsync(StudentAnswer answer, CancellationToken cancellationToken = default);

    void UpdateStudentAnswer(StudentAnswer answer);

    /// <summary>
    /// Registers a brand-new option of an already tracked question as an explicit INSERT. Adding it only to the
    /// question's navigation made the import-draft sync and publish fail with ConcurrentUpdate (HTTP 409).
    /// </summary>
    void AddQuestionOption(AssignmentQuestionOption option);

    Task AddStudentAnswerAttachmentAsync(
        StudentAnswerAttachment attachment,
        CancellationToken cancellationToken = default);

    Task<bool> HasAttemptsAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default);

    Task<Assignment?> GetAssignmentForTeacherGradingAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default);

    Task<AssignmentSubmission?> GetSubmissionByIdAsync(Guid submissionId, CancellationToken cancellationToken = default);

    Task<AssignmentSubmission?> GetSubmissionByAssignmentAndStudentAsync(Guid assignmentId, Guid studentId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AssignmentSubmission>> GetSubmissionsByAssignmentAsync(Guid assignmentId, CancellationToken cancellationToken = default);

    Task AddSubmissionAsync(AssignmentSubmission submission, CancellationToken cancellationToken = default);

    void UpdateSubmission(AssignmentSubmission submission);

    Task<IReadOnlyList<AssignmentAttempt>> GetAttemptsByAssignmentAsync(Guid assignmentId, bool includeDetails = false, CancellationToken cancellationToken = default);

    Task<AttemptAnswerAnnotation?> GetAttemptAnswerAnnotationAsync(
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default);

    Task AddAttemptAnswerAnnotationAsync(
        AttemptAnswerAnnotation annotation,
        CancellationToken cancellationToken = default);

    void UpdateAttemptAnswerAnnotation(AttemptAnswerAnnotation annotation);

    Task<IReadOnlyList<AssignmentDeadlineCandidate>> GetPublishedAssignmentsWithDeadlineBetweenAsync(
        DateTime fromExclusive,
        DateTime toInclusive,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> GetActiveStudentUserIdsWithoutSubmissionAsync(
        Guid assignmentId,
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<AssignmentSubmissionCounts> GetSubmissionCountsAsync(
        Guid assignmentId,
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> GetInProgressAttemptIdsAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default);

    Task<bool> HasAttemptsAwaitingGradingAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Latest graded attempt of each active student in the class.
    /// </summary>
    Task<IReadOnlyList<GradedAttemptRecipient>> GetGradedAttemptRecipientsAsync(
        Guid assignmentId,
        Guid classId,
        CancellationToken cancellationToken = default);
}

