namespace TuteClass.API.Contracts.Assignments;

public sealed record TeacherAssignmentSessionLessonResponse(
    Guid LessonId,
    int? LessonNumber,
    string? Title);

public sealed record TeacherAssignmentSessionResponse(
    Guid SessionId,
    DateTime StartDateTime,
    DateTime EndDateTime,
    string Status,
    TeacherAssignmentSessionLessonResponse? Lesson);

public sealed record TeacherAssignmentListItemResponse(
    Guid AssignmentId,
    Guid ClassId,
    Guid? SessionId,
    Guid? LessonId,
    string Title,
    string? AssignmentType,
    bool IsExam,
    string? Description,
    DateTime? Deadline,
    int? DurationMinutes,
    bool AllowLateSubmission,
    string Status,
    int SubmittedCount,
    int TotalStudentCount,
    int NeedsGradingCount,
    TeacherAssignmentSessionResponse? Session,
    Guid? ImportJobId);

public sealed record SaveTeacherAttemptGradesRequest(
    string? GeneralComment,
    IReadOnlyList<SaveTeacherQuestionGradeRequest>? QuestionGrades,
    Guid? ExpectedVersion = null);

public sealed record SaveTeacherQuestionGradeRequest(
    Guid QuestionId,
    decimal? Score,
    string? Comment);

public sealed record SaveAttemptAnnotationsRequest(
    int ExpectedRevision,
    IReadOnlyList<AttemptAnnotationLayerRequest>? Layers);

public sealed record AttemptAnnotationLayerRequest(
    string LayerKey,
    int PageIndex,
    System.Text.Json.JsonElement Annotations);
