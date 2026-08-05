using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Schedules;

public class Lesson : SoftDeletableEntity
{
    public Guid LessonId { get; set; } = Guid.NewGuid();

    public Guid ClassId { get; set; }

    public Guid? SessionId { get; set; }

    public string Title { get; set; } = string.Empty;

    public DateTime LessonDate { get; set; }

    public string? ContentSummary { get; set; }

    public string? TeacherNote { get; set; }

    public string Status { get; set; } = string.Empty;

    public ClassEntity Class { get; set; } = null!;

    public ClassSession? Session { get; set; }

    public ICollection<Attendance> Attendances { get; set; } = [];

    public ICollection<LearningMaterial> LearningMaterials { get; set; } = [];

    public ICollection<Assignment> Assignments { get; set; } = [];

    public ICollection<Comment> Comments { get; set; } = [];
}
