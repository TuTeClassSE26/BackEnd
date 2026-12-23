namespace TuteClass.Application.Services.Classes.Models;

public sealed record CreateClassOptionsDto(
    IReadOnlyList<SubjectOptionDto> Subjects,
    IReadOnlyList<GradeLevelOptionDto> GradeLevels);
