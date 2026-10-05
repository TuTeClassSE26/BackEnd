using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Materials;

public class LearningMaterial : SoftDeletableEntity
{
    public Guid MaterialId { get; set; } = Guid.NewGuid();

    public Guid? ClassId { get; set; }
    public Guid? FolderId { get; set; }
    public MaterialFolder? Folder { get; set; }

    public long FileSize { get; set; }
    public string? ContentType { get; set; }
    public string? StorageBucket { get; set; }

    public Guid? LessonId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? FileName { get; set; }

    public string FileUrl { get; set; } = string.Empty;

    public string MaterialType { get; set; } = string.Empty;

    public string? ExtractedText { get; set; }

    public bool AIProcessed { get; set; }

    public string? Summary { get; set; }

    public Guid UploadedByUserId { get; set; }

    public ClassEntity? Class { get; set; }

    public Lesson? Lesson { get; set; }

    public User UploadedByUser { get; set; } = null!;
}
