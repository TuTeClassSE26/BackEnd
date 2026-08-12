namespace TuteClass.Domain.Entities.Classes;

public class ClassSettings
{
    public Guid ClassId { get; set; }

    public bool RequireStudentApproval { get; set; } = false;

    public bool AllowStudentLeave { get; set; } = true;

    public bool AllowStudentViewGrades { get; set; } = false;

    public bool AllowFeedActivity { get; set; } = true;

    public ClassEntity Class { get; set; } = null!;
}
