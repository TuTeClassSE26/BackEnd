namespace TuteClass.API.Contracts.Users;

public sealed record UpdateMyProfileRequest(
    string FullName,
    string? Phone,
    DateTime? DateOfBirth,
    string? SchoolName,
    string? ParentName,
    string? ParentPhone);
