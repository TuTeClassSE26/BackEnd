namespace TuteClass.API.Contracts.Users;

public sealed record UpdateMyProfileRequest(
    string FullName,
    string? Phone,
    string? BankAccountNumber,
    string? BankName,
    string? BankAccountHolderName,
    DateTime? DateOfBirth,
    string? SchoolName,
    string? ParentName,
    string? ParentPhone);
