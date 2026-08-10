using MediatR;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Auth.DTOs;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Features.Auth.Commands.Register;

public sealed class RegisterCommandHandler(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    ILogger<RegisterCommandHandler> logger) : IRequestHandler<RegisterCommand, RegisterResponseDto>
{
    public async Task<RegisterResponseDto> Handle(RegisterCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        var existingUser = await userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (existingUser is not null)
        {
            logger.LogWarning("User registration rejected because the account already exists");
            throw new ConflictException("An account with this email address already exists.");
        }

        var requestedRoleName = string.IsNullOrWhiteSpace(request.Role) ? "Student" : request.Role.Trim();
        var role = await userRepository.GetRoleByNameAsync(requestedRoleName, cancellationToken);
        if (role is null)
        {
            logger.LogWarning("Public registration rejected for unsupported role {Role}", requestedRoleName);
            throw new BadRequestException($"Role '{requestedRoleName}' was not found.");
        }

        if (role.RoleName.Equals("Admin", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Public registration rejected for unsupported role {Role}", role.RoleName);
            throw new BadRequestException("Self-registration as Admin is not permitted.");
        }

        var isStudent = role.RoleName.Equals("Student", StringComparison.OrdinalIgnoreCase);
        var isTeacher = role.RoleName.Equals("Teacher", StringComparison.OrdinalIgnoreCase);
        if (!isStudent && !isTeacher)
        {
            logger.LogWarning("Public registration rejected for unsupported role {Role}", role.RoleName);
            throw new BadRequestException("Public registration is available only for Student or Teacher roles.");
        }

        var hashedPassword = passwordHasher.Hash(request.Password);

        var user = new User
        {
            UserId = Guid.NewGuid(),
            RoleId = role.RoleId,
            FullName = request.FullName.Trim(),
            Email = normalizedEmail,
            Provider = "Local",
            Status = "Active",
            EmailVerified = false,
            PasswordHash = hashedPassword,
            Role = role
        };

        if (role.RoleId == 2 || isTeacher)
        {
            user.TeacherProfile = new TeacherProfile { UserId = user.UserId };
        }
        else if (role.RoleId == 3 || isStudent)
        {
            user.StudentProfile = new StudentProfile { UserId = user.UserId };
        }

        await userRepository.AddAsync(user, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "User registration completed for {UserId} with role {Role}",
            user.UserId,
            role.RoleName);

        return new RegisterResponseDto(
            user.UserId,
            user.FullName,
            user.Email,
            role.RoleName,
            user.CreatedAt);
    }
}
