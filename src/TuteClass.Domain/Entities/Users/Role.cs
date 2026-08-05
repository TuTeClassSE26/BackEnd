using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Users;

public class Role : SoftDeletableEntity
{
    public int RoleId { get; set; }

    public string RoleName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public ICollection<User> Users { get; set; } = [];
}
