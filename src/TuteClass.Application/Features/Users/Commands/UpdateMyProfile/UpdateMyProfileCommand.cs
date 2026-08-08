using MediatR;
using TuteClass.Application.Features.Users.DTOs;

namespace TuteClass.Application.Features.Users.Commands.UpdateMyProfile;

public sealed record UpdateMyProfileCommand(
    string FullName,
    string? Phone,
    string? BankAccountNumber,
    string? BankName,
    string? BankAccountHolderName,
    DateTime? DateOfBirth,
    string? SchoolName,
    string? ParentName,
    string? ParentPhone) : IRequest<UserProfileDto>;
