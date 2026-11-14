namespace TuteClass.Application.Services.Admin.Models;

public sealed record AdminAiRequestDto(
    Guid AIRequestId,
    Guid UserId,
    string UserFullName,
    string UserEmail,
    string FeatureType,
    int TokenUsed,
    decimal? Cost,
    DateTime CreatedAt
);

