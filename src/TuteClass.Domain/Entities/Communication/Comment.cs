using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Communication;

public class Comment : SoftDeletableEntity
{
    public Guid CommentId { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public Guid? LessonId { get; set; }

    public Guid? AssignmentId { get; set; }

    public Guid? ParentCommentId { get; set; }

    public string Content { get; set; } = string.Empty;

    public User User { get; set; } = null!;

    public Lesson? Lesson { get; set; }

    public Assignment? Assignment { get; set; }

    public Comment? ParentComment { get; set; }

    public ICollection<Comment> Replies { get; set; } = [];
}
