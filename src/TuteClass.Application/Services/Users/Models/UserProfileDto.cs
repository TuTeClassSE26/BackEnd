namespace TuteClass.Application.Services.Users.Models;

public sealed record UserProfileDto(
    Guid UserId,
    string FullName,
    string Email,
    string? Phone,
    string? AvatarUrl,
    string RoleName,
    bool EmailVerified,
    string Provider,
    TeacherBankDto? TeacherBank,
    StudentProfileDto? StudentProfile);

public sealed record TeacherBankDto(
    string? BankAccountNumber,
    string? BankName,
    string? BankAccountHolderName);

public sealed record StudentProfileDto(
    DateTime? DateOfBirth,
    string? SchoolName,
    string? ParentName,
    string? ParentPhone);
