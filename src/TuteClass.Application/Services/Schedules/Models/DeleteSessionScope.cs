namespace TuteClass.Application.Services.Schedules.Models;

/// <summary>Phạm vi xóa khi buổi học thuộc một lịch lặp.</summary>
public enum DeleteSessionScope
{
    /// <summary>Chỉ buổi đang chọn.</summary>
    Single,

    /// <summary>Buổi đang chọn và các buổi sau nó trong cùng lịch lặp.</summary>
    Following,

    /// <summary>Tất cả các buổi của lịch lặp.</summary>
    All,

    /// <summary>
    /// Buổi đang chọn và các buổi sau nó có cùng thứ trong tuần (theo giờ Việt Nam); các thứ khác giữ nguyên.
    /// Thứ đó được bỏ khỏi lịch lặp. Nếu lịch lặp chỉ có một thứ thì xử lý như <see cref="Following"/>.
    /// </summary>
    SameWeekdayFollowing
}
