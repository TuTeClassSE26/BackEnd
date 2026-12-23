namespace TuteClass.Application.Services.Users.Models;

public sealed record UpdateMyProfileInput(
    string FullName,
    string? Phone,
    DateTime? DateOfBirth,
    string? SchoolName,
    string? ParentName,
    string? ParentPhone);
