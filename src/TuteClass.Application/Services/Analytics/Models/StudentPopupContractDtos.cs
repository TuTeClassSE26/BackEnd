namespace TuteClass.Application.Services.Analytics.Models;

/// <summary>Codes shared with FrontEnd popup (ban-giao-du-lieu-be-popup-hoc-sinh).</summary>
public static class StudentPopupCodes
{
    public const string Excellent = "Excellent";
    public const string Good = "Good";
    public const string Fair = "Fair";
    public const string Average = "Average";
    public const string Weak = "Weak";

    public const string Up = "Up";
    public const string Down = "Down";
    public const string Stable = "Stable";
    public const string Insufficient = "Insufficient";

    public const string Remember = "Remember";
    public const string Understand = "Understand";
    public const string Apply = "Apply";

    public const string Graded = "Graded";
    public const string Ungraded = "Ungraded";

    public const string Present = "Present";
    public const string Absent = "Absent";
    public const string Unknown = "Unknown";

    public const string LowAcademic = "LowAcademic";
    public const string FrequentAbsence = "FrequentAbsence";
}

public sealed record TopicRateDto(
    string TopicName,
    decimal? CorrectRate,
    string? TargetRef = null,
    string? Dimension = null,
    string? AssessmentId = null);

public sealed record ThinkingLevelDto(string Level, decimal? CorrectRate);

public sealed record OverviewPointDto(
    Guid AssignmentId,
    string Title,
    DateTime GradedAt,
    decimal Score);

public sealed record OverviewSavedCommentDto(
    string InputHash,
    DateTime GeneratedAt,
    object Output);

public sealed record StudentOverviewDto(
    decimal? AverageScore,
    string? AcademicLevel,
    string Trend,
    decimal? ScoreDelta,
    IReadOnlyList<TopicRateDto> Strengths,
    IReadOnlyList<TopicRateDto> Weaknesses,
    IReadOnlyList<OverviewPointDto> Points,
    string AiInputHash,
    OverviewSavedCommentDto? SavedComment,
    StructuredAIInsightsResult? SavedInsights = null,
    StructuredAIInsightsResult? SavedHighlightInsights = null,
    string? HighlightInputHash = null);

/// <summary>
/// Result of the single "Nhận xét" action. <c>Changed = false</c> means no new data since the
/// latest saved review, so nothing was regenerated and the saved review is returned.
/// </summary>
public sealed record StudentReviewResult(
    bool Changed,
    StructuredAIInsightsResult? Overview,
    StructuredAIInsightsResult? Highlights);

/// <summary>Class-wide pre-check: which active students would get a new review.</summary>
public sealed record ClassReviewPreview(
    int TotalStudents,
    IReadOnlyList<Guid> ChangedStudentIds,
    int NoDataStudents);

/// <summary>
/// Result of the class-wide "Nhận xét cả lớp" button. <c>QueuedStudents = 0</c> and
/// <c>AlreadyRunning = false</c> means nothing changed since the last reviews.
/// </summary>
public sealed record ClassReviewResult(
    int TotalStudents,
    int QueuedStudents,
    int NoDataStudents,
    bool AlreadyRunning);

public sealed record AssignmentAnalysisDto(
    Guid AssignmentId,
    string Title,
    DateTime GradedAt,
    decimal Score,
    string Trend,
    decimal? ScoreDelta,
    IReadOnlyList<TopicRateDto> Topics,
    IReadOnlyList<ThinkingLevelDto> ThinkingLevels,
    string? TeacherComment);

public sealed record LearningProcessAttendanceDto(int PresentSessions, int CompletedSessions);

public sealed record LearningProcessAssignmentDto(
    Guid AssignmentId,
    string Title,
    string GradingStatus,
    decimal? Score,
    DateTime? GradedAt);

public sealed record LearningProcessSessionDto(
    Guid SessionId,
    int SessionNumber,
    DateTime StartDateTime,
    string? LessonTitle,
    string AttendanceStatus,
    int AssignmentCount,
    IReadOnlyList<LearningProcessAssignmentDto> Assignments);

public sealed record LearningProcessDto(
    LearningProcessAttendanceDto Attendance,
    IReadOnlyList<LearningProcessSessionDto> Sessions);

public sealed record StudentClassNoteDto(
    Guid NoteId,
    Guid ClassId,
    Guid StudentId,
    string Title,
    string Content,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

public sealed record StudentClassNotesListDto(IReadOnlyList<StudentClassNoteDto> Items);

public sealed record UpsertStudentClassNoteInput(string Title, string Content);

/// <summary>One class session for the teacher popup: AttendanceStatus is Present, Absent or null (not finished yet).</summary>
public sealed record StudentProgressSessionDto(
    Guid SessionId,
    DateTime StartDateTime,
    DateTime EndDateTime,
    string? AttendanceStatus,
    string? LessonTitle);
