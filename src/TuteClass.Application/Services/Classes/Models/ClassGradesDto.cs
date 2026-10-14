namespace TuteClass.Application.Services.Classes.Models;

public sealed record ClassGradesDto(
    Guid ClassId,
    string ClassName,
    IReadOnlyList<ClassStudentGradeSummaryDto> Grades);

public sealed record ClassStudentGradeSummaryDto(
    Guid StudentId,
    string StudentName,
    AvailabilityStubDto GradesSummary);
