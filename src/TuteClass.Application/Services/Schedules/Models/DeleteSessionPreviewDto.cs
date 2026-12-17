namespace TuteClass.Application.Services.Schedules.Models;

/// <summary>Số buổi sẽ bị xóa và được giữ lại cho một phạm vi xóa.</summary>
public record DeleteScopePreviewDto(
    int DeleteCount,
    int KeptCount);

/// <summary>
/// Xem trước kết quả xóa cho từng phạm vi. <see cref="Following"/> và <see cref="All"/> chỉ có khi buổi thuộc lịch lặp.
/// </summary>
public record DeleteSessionPreviewDto(
    Guid SessionId,
    Guid? PatternId,
    bool CanDeleteSingle,
    string? SingleBlockedReason,
    DeleteScopePreviewDto? Following,
    DeleteScopePreviewDto? All);
