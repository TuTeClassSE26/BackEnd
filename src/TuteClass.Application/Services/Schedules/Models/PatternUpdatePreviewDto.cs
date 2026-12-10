namespace TuteClass.Application.Services.Schedules.Models;

/// <summary>
/// Kết quả chạy thử một lần sửa lịch lặp: vị trí mới của từng buổi sẽ được dời/tạo,
/// danh sách buổi hiện tại bị ảnh hưởng (dời hoặc xóa) và số lượng theo từng loại.
/// </summary>
public sealed record PatternUpdatePreviewDto(
    IReadOnlyList<PatternPreviewSlotDto> Slots,
    IReadOnlyList<Guid> AffectedSessionIds,
    int KeptCount,
    int UpdatedCount,
    int CreatedCount,
    int DeletedCount,
    string? ConflictMessage);

/// <summary>Một buổi sau khi sửa. SessionId null nghĩa là buổi sẽ được tạo mới.</summary>
public sealed record PatternPreviewSlotDto(
    Guid? SessionId,
    DateTime StartDateTime,
    DateTime EndDateTime);
