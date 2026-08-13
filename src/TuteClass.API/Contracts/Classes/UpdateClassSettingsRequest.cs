namespace TuteClass.API.Contracts.Classes;

public record UpdateClassSettingsRequest(
    string ClassName,
    string? ImageUrl,
    string GradeLevel,
    string? Description,
    string FeeType,
    decimal FeeAmount,
    string Status,
    ClassSettingsRequest Settings);
