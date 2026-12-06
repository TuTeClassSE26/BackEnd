using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.Services.Analytics;

public interface IStudentAssessmentService
{
    Task<StudentOverviewDto> GetOverviewAsync(
        Guid classId,
        Guid studentId,
        string? fromDate = null,
        string? toDate = null,
        CancellationToken cancellationToken = default);

    Task<AssignmentAnalysisDto> GetAssignmentAnalysisAsync(
        Guid classId,
        Guid studentId,
        Guid assignmentId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, StudentListAssessmentFields>> GetListFieldsForStudentsAsync(
        Guid classId,
        IReadOnlyCollection<Guid> studentIds,
        IReadOnlyDictionary<Guid, (int Present, int Completed)>? attendanceByStudent = null,
        CancellationToken cancellationToken = default);

    Task<GenerateAssessmentCommentResultDto> GenerateCommentAsync(
        Guid classId,
        Guid studentId,
        string? fromDate = null,
        string? toDate = null,
        bool force = false,
        CancellationToken cancellationToken = default);

    Task<StructuredAIInsightsResult> GenerateInsightsAsync(
        Guid classId,
        Guid studentId,
        string scope,
        string? targetRef = null,
        string? fromDate = null,
        string? toDate = null,
        bool force = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Single "Nhận xét" action (overview + strengths/weaknesses). Only regenerates when the
    /// student's data changed since the latest saved review.
    /// </summary>
    Task<StudentReviewResult> ReviewAsync(
        Guid classId,
        Guid studentId,
        string? fromDate = null,
        string? toDate = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Class-wide "Nhận xét cả lớp": checks every active student and queues a background review for
    /// those whose data changed. Returns zero queued students when nothing changed.
    /// </summary>
    Task<ClassReviewResult> ReviewClassAsync(Guid classId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Raw mastery signals for the learning-path planner (teacher only, whole history, legacy calculator rules).
    /// </summary>
    Task<LearningSignalSnapshot> GetLearningSignalsAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default);

    Task<StudentAssessmentProfileDto> GetStudentAssessmentAsync(
        Guid classId,
        Guid studentId,
        string? fromDate = null,
        string? toDate = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Per-session attendance and lesson title for one student (teacher popup "Quá trình học tập").
    /// A finished session with no "Present" record counts as absent, matching the attendance summary.
    /// </summary>
    Task<IReadOnlyList<StudentProgressSessionDto>> GetProgressSessionsAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default);

    Task<StudentClassNotesListDto> ListNotesAsync(
        Guid classId,
        Guid studentId,
        string? q = null,
        CancellationToken cancellationToken = default);

    Task<StudentClassNoteDto> CreateNoteAsync(
        Guid classId,
        Guid studentId,
        UpsertStudentClassNoteInput input,
        CancellationToken cancellationToken = default);

    Task<StudentClassNoteDto> UpdateNoteAsync(
        Guid classId,
        Guid studentId,
        Guid noteId,
        UpsertStudentClassNoteInput input,
        CancellationToken cancellationToken = default);

    Task DeleteNoteAsync(
        Guid classId,
        Guid studentId,
        Guid noteId,
        CancellationToken cancellationToken = default);
}

public sealed record StudentListAssessmentFields(
    decimal? AverageScore,
    string? AcademicLevel,
    IReadOnlyList<string> AttentionReasons,
    bool HasNote);
