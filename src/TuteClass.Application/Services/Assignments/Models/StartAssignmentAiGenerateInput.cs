using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.Services.Assignments.Models;

public sealed record StartAssignmentAiGenerateInput(
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    Guid TextbookSeriesId,
    IReadOnlyList<AssignmentMatrixRow> Matrix,
    decimal TotalScore);

public sealed record StartAssignmentAiGenerateResultDto(
    Guid JobId,
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    string Status,
    int Progress,
    string Message);
