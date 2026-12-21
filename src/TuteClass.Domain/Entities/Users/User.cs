using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Users;

public class User : AuditableEntity
{
    public Guid UserId { get; set; } = Guid.NewGuid();

    public int RoleId { get; set; }

    public string FullName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string? GoogleId { get; set; }

    public string Provider { get; set; } = string.Empty;

    public bool EmailVerified { get; set; }

    public string? PasswordHash { get; set; }

    /// <summary>True while the password was chosen by an admin; the user is gently reminded to change it.</summary>
    public bool PasswordChangeSuggested { get; set; }

    public string? Phone { get; set; }

    public string? AvatarUrl { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateTime? LastLoginAt { get; set; }

    public Role Role { get; set; } = null!;

    public TeacherProfile? TeacherProfile { get; set; }

    public StudentProfile? StudentProfile { get; set; }

    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];

    public ICollection<UserToken> UserTokens { get; set; } = [];

    public ICollection<Notification> Notifications { get; set; } = [];

    public ICollection<AIRequest> AIRequests { get; set; } = [];

    public ICollection<AIUsageLimit> AIUsageLimits { get; set; } = [];

    public ICollection<Comment> Comments { get; set; } = [];

    public ICollection<ActivityLog> ActivityLogs { get; set; } = [];

    public ICollection<ClassInvitation> ClassInvitations { get; set; } = [];

    public ICollection<LearningMaterial> LearningMaterials { get; set; } = [];

    public ICollection<SubjectRequest> ReviewedSubjectRequests { get; set; } = [];
}
