namespace TuteClass.Application.Services.Schedules.Models;

/// <param name="DeletedCount">Số buổi đã xóa.</param>
/// <param name="KeptCount">Số buổi trong phạm vi được giữ lại (đã diễn ra, đã điểm danh hoặc có bài tập).</param>
public record DeleteSessionResultDto(
    Guid SessionId,
    string Message,
    int DeletedCount = 1,
    int KeptCount = 0,
    IReadOnlyList<Guid>? DeletedSessionIds = null);
