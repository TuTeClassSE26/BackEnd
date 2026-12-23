using TuteClass.Domain.Common;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Curriculum;

public class CurriculumNode : SoftDeletableEntity
{
    public Guid CurriculumNodeId { get; set; }

    public Guid SubjectId { get; set; }

    public Guid TextbookSeriesId { get; set; }

    public Guid? ParentId { get; set; }

    /// <summary>Cùng storage value với <see cref="ClassGradeLevel"/>, ví dụ Grade10.</summary>
    public string GradeLevel { get; set; } = string.Empty;

    public CurriculumNodeType NodeType { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Requirement { get; set; }

    /// <summary>Mức độ của yêu cầu cần đạt: Recognize, Understand, Apply, ApplyHigh. Null khi câu không phải yêu cầu cần đạt.</summary>
    public string? RequirementLevel { get; set; }

    /// <summary>Tên chương trình gốc khi môn bị gộp theo cấp, ví dụ Tiếng Việt hoặc Khoa học tự nhiên.</summary>
    public string? ProgramLabel { get; set; }

    public int SortOrder { get; set; }
}
