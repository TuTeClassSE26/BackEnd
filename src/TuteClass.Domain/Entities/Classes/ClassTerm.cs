using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Classes;

/// <summary>
/// Kỳ / đợt dạy của giáo viên (ví dụ "Học kỳ 1 2026-2027", "Hè 2027", "Ôn thi vào 10").
/// Là gốc của cây quản lý lớp: Kỳ → Khối → Lớp. Lớp chưa gán kỳ nằm ở nhóm "Chưa xếp kỳ".
/// </summary>
public sealed class ClassTerm : AuditableEntity
{
    public Guid TermId { get; set; } = Guid.NewGuid();

    public Guid TeacherId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string NormalizedName { get; set; } = string.Empty;

    public DateOnly StartDate { get; set; }

    public DateOnly? EndDate { get; set; }

    public TeacherProfile Teacher { get; set; } = null!;

    public ICollection<ClassEntity> Classes { get; set; } = [];
}
