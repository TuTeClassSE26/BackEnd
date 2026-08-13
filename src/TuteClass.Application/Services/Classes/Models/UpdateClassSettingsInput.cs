namespace TuteClass.Application.Services.Classes.Models;

public record UpdateClassSettingsInput(
    string ClassName,
    string? ImageUrl,
    string GradeLevel,
    string? Description,
    string FeeType,
    decimal FeeAmount,
    string Status,
    ClassSettingsInput Settings);
