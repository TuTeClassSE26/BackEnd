namespace TuteClass.Application.Services.Classes.Models;

public record CreateClassInput(
    string ClassName,
    string? ImageUrl,
    Guid SubjectId,
    string GradeLevel,
    string? Description = null,
    ClassSettingsInput? Settings = null,
    Guid? TermId = null);
