namespace TuteClass.Application.Services.Schedules.Models;

/// <summary>Phạm vi xóa khi buổi học thuộc một lịch lặp.</summary>
public enum DeleteSessionScope
{
    /// <summary>Chỉ buổi đang chọn.</summary>
    Single,

    /// <summary>Buổi đang chọn và các buổi sau nó trong cùng lịch lặp.</summary>
    Following,

    /// <summary>Tất cả các buổi của lịch lặp.</summary>
    All
}
