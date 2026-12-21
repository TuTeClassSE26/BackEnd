namespace TuteClass.Application.Services.Classes.Models;

public record ClassSettingsDetailDto(
    Guid ClassId,
    string ClassName,
    string? ImageUrl,
    SubjectSummaryDto Subject,
    string GradeLevel,
    string? Description,
    string FeeType,
    decimal FeeAmount,
    string Status,
    ClassSettingsDto Settings,
    string? CancelReason = null);
