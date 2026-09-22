using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Communication;

public class ChatAttachment : AuditableEntity
{
    public Guid AttachmentId { get; set; } = Guid.NewGuid();

    public Guid ConversationId { get; set; }

    public Guid UploadedByUserId { get; set; }

    public Guid? MessageId { get; set; }

    public string BucketName { get; set; } = string.Empty;

    public string StorageRegion { get; set; } = string.Empty;

    public string ObjectKey { get; set; } = string.Empty;

    public string Sha256 { get; set; } = string.Empty;

    public string? S3VersionId { get; set; }

    public string OriginalFileName { get; set; } = string.Empty;

    public string MediaKind { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public int? DurationMs { get; set; }

    public int? Width { get; set; }

    public int? Height { get; set; }

    public string Status { get; set; } = ChatAttachmentStatus.Pending;

    public DateTime? ExpiresAt { get; set; }

    public ChatConversation Conversation { get; set; } = null!;

    public ChatMessage? Message { get; set; }

    public User UploadedBy { get; set; } = null!;
}
