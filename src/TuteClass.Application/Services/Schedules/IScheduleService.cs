using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.Application.Services.Schedules;

/// <summary>
/// Schedules use cases. Add methods here — do not create another service for this module.
/// </summary>
public interface IScheduleService
{
    Task<AttendanceSheetDto> GetAttendanceAsync(Guid sessionId, CancellationToken cancellationToken = default);
    Task<AttendanceSheetDto> SaveAttendanceAsync(Guid sessionId, SaveAttendanceInput input, CancellationToken cancellationToken = default);
    Task<MyAttendanceDto> GetMyAttendanceAsync(Guid sessionId, CancellationToken cancellationToken = default);
    Task<int> SaveDefaultAttendanceForCompletedSessionsAsync(CancellationToken cancellationToken = default);

    Task<CalendarConfigDto> GetCalendarConfigAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<SessionDetailDto> GetSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default);

    Task<SessionDetailDto> UpdateSessionAsync(
        Guid sessionId,
        UpdateSessionInput input,
        CancellationToken cancellationToken = default);

    Task<SessionDetailDto> UpdateSessionStatusAsync(
        Guid sessionId,
        UpdateSessionStatusInput input,
        CancellationToken cancellationToken = default);

    Task<PatternDetailDto> GetPatternAsync(
        Guid patternId,
        CancellationToken cancellationToken = default);

    Task<ScheduleCalendarResponseDto> GetCalendarAsync(
        DateTime startDate,
        DateTime endDate,
        Guid? classId = null,
        CancellationToken cancellationToken = default);

    Task<LessonSummaryDto> UpdateSessionLessonAsync(
        Guid sessionId,
        UpdateSessionLessonInput input,
        CancellationToken cancellationToken = default);

    Task<SessionCommentListDto> GetSessionCommentsAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default);

    Task<SessionCommentDto> CreateSessionCommentAsync(
        Guid sessionId,
        CreateSessionCommentInput input,
        CancellationToken cancellationToken = default);

    Task<SessionCommentDto> UpdateSessionCommentAsync(
        Guid sessionId,
        Guid commentId,
        UpdateSessionCommentInput input,
        CancellationToken cancellationToken = default);

    Task DeleteSessionCommentAsync(
        Guid sessionId,
        Guid commentId,
        CancellationToken cancellationToken = default);

    Task<TeacherSessionStatsDto> GetTeacherSessionStatsAsync(
        DateTime startDate,
        DateTime endDate,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ClassItemDto>> GetMyClassesAsync(
        CancellationToken cancellationToken = default);

    Task<CreateScheduleResultDto> CreateScheduleAsync(
        CreateScheduleInput input,
        CancellationToken cancellationToken = default);

    Task<UpdatePatternResultDto> UpdatePatternAsync(
        Guid patternId,
        UpdatePatternInput input,
        CancellationToken cancellationToken = default);

    Task<PatternUpdatePreviewDto> PreviewPatternUpdateAsync(
        Guid patternId,
        UpdatePatternInput input,
        CancellationToken cancellationToken = default);

    Task<ConvertToRecurringResultDto> ConvertToRecurringAsync(
        Guid sessionId,
        ConvertToRecurringInput input,
        CancellationToken cancellationToken = default);

    Task<DeleteSessionPreviewDto> PreviewDeleteSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Xóa buổi học. Với buổi thuộc lịch lặp, <paramref name="scope"/> chọn chỉ buổi này, buổi này và các buổi sau,
    /// hoặc tất cả các buổi; buổi đã diễn ra, đã điểm danh hoặc có bài tập luôn được giữ lại.
    /// </summary>
    Task<DeleteSessionResultDto> DeleteSessionAsync(
        Guid sessionId,
        DeleteSessionScope scope = DeleteSessionScope.Single,
        CancellationToken cancellationToken = default);
}
