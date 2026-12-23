namespace TuteClass.API.Contracts.Classes;

public record CreateClassRequest(
    string ClassName,
    string? ImageUrl,
    Guid SubjectId,
    string GradeLevel,
    string? Description,
    ClassSettingsRequest? Settings,
    Guid? TermId = null);
