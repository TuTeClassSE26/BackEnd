using MediatR;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Users.DTOs;
using TuteClass.Application.Features.Users.Queries.GetMyProfile;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Features.Users.Commands.UpdateMyProfile;

public sealed class UpdateMyProfileCommandHandler(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser) : IRequestHandler<UpdateMyProfileCommand, UserProfileDto>
{
    public async Task<UserProfileDto> Handle(UpdateMyProfileCommand request, CancellationToken cancellationToken)
    {
        var userId = GetMyProfileQueryHandler.RequireUserId(currentUser);

        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: false, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        user.FullName = request.FullName.Trim();
        user.Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();

        if (user.TeacherProfile is not null)
        {
            user.TeacherProfile.BankAccountNumber = Normalize(request.BankAccountNumber);
            user.TeacherProfile.BankName = Normalize(request.BankName);
            user.TeacherProfile.BankAccountHolderName = Normalize(request.BankAccountHolderName);
        }

        if (user.StudentProfile is not null)
        {
            user.StudentProfile.DateOfBirth = request.DateOfBirth;
            user.StudentProfile.SchoolName = Normalize(request.SchoolName);
            user.StudentProfile.ParentName = Normalize(request.ParentName);
            user.StudentProfile.ParentPhone = Normalize(request.ParentPhone);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return GetMyProfileQueryHandler.Map(user);
    }

    private static string? Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
