using MediatR;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Users.DTOs;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Features.Users.Queries.GetMyProfile;

public sealed class GetMyProfileQueryHandler(
    IUserRepository userRepository,
    ICurrentUser currentUser) : IRequestHandler<GetMyProfileQuery, UserProfileDto>
{
    public async Task<UserProfileDto> Handle(GetMyProfileQuery request, CancellationToken cancellationToken)
    {
        var userId = RequireUserId(currentUser);

        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        return Map(user);
    }

    internal static Guid RequireUserId(ICurrentUser currentUser)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        return currentUser.UserId.Value;
    }

    internal static UserProfileDto Map(User user)
    {
        TeacherBankDto? teacherBank = null;
        if (user.TeacherProfile is { } teacher)
        {
            teacherBank = new TeacherBankDto(
                teacher.BankAccountNumber,
                teacher.BankName,
                teacher.BankAccountHolderName);
        }

        StudentProfileDto? studentProfile = null;
        if (user.StudentProfile is { } student)
        {
            studentProfile = new StudentProfileDto(
                student.DateOfBirth,
                student.SchoolName,
                student.ParentName,
                student.ParentPhone);
        }

        return new UserProfileDto(
            user.UserId,
            user.FullName,
            user.Email,
            user.Phone,
            user.AvatarUrl,
            user.Role.RoleName,
            user.EmailVerified,
            user.Provider,
            teacherBank,
            studentProfile);
    }
}
