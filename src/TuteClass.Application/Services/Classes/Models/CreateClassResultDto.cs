namespace TuteClass.Application.Services.Classes.Models;

public record CreateClassResultDto(
    Guid ClassId,
    string ClassName,
    string? ImageUrl,
    SubjectSummaryDto Subject,
    string GradeLevel,
    string? Description,
    string Status,
    ClassSettingsDto Settings,
    DateTime CreatedAt);
