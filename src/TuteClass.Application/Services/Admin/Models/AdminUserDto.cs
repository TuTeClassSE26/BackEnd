namespace TuteClass.Application.Services.Admin.Models;

public sealed record AdminUserDto(
    Guid UserId,
    string FullName,
    string Email,
    string? Phone,
    string? AvatarUrl,
    string RoleName,
    string Status,
    bool EmailVerified,
    DateTime CreatedAt,
    DateTime? LastLoginAt
);

public sealed record AdminUserDetailDto(
    Guid UserId,
    string FullName,
    string Email,
    string? Phone,
    string? AvatarUrl,
    string RoleName,
    string Status,
    bool EmailVerified,
    DateTime CreatedAt,
    DateTime? LastLoginAt,
    // Teacher specific
    string? BankName,
    string? BankAccountNumber,
    string? BankAccountHolderName,
    int? TotalClassesTaught,
    // Student specific
    string? SchoolName,
    string? ParentName,
    string? ParentPhone,
    int? TotalClassesEnrolled
);

public sealed record AdminCreateUserInput(
    string FullName,
    string Email,
    string Password,
    string Role,
    string? Phone
);
