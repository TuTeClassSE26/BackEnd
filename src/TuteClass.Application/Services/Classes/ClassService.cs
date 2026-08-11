using FluentValidation;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Services.Classes;

/// <summary>
/// Skeleton implementation for Classes. Inject repositories/ports and implement use cases in this class.
/// </summary>
public sealed class ClassService(
    IClassRepository classRepository,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    ISecureTokenGenerator tokenGenerator,
    IAuthLinkBuilder authLinkBuilder,
    IValidator<GenerateClassInvitationInput> generateInvitationValidator,
    ILogger<ClassService> logger) : IClassService
{
    private const int InviteCodeLength = 8;
    private const int InviteTokenByteLength = 48;
    private const int MaxGenerateAttempts = 5;

    public async Task<ClassInvitationDto> GenerateInvitationAsync(
        Guid classId,
        GenerateClassInvitationInput input,
        CancellationToken cancellationToken = default)
    {
        await generateInvitationValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var userId = RequireUserId(currentUser);

        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        if (user.TeacherProfile is null)
        {
            throw new BadRequestException("Only teachers can generate class invitations.");
        }

        var classEntity = await classRepository.GetByIdAsync(classId, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassEntity), classId);

        if (classEntity.TeacherId != user.TeacherProfile.TeacherId)
        {
            throw new UnauthorizedException("You can only generate invitations for your own classes.");
        }

        var invitation = new ClassInvitation
        {
            ClassId = classId,
            InviteCode = await GenerateUniqueInviteCodeAsync(cancellationToken),
            InviteToken = await GenerateUniqueInviteTokenAsync(cancellationToken),
            MaxUses = input.MaxUses,
            UsedCount = 0,
            ExpiresAt = input.ExpiresAt,
            IsActive = true,
            CreatedByUserId = userId
        };

        await classRepository.AddInvitationAsync(invitation, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Generated invitation {InvitationId} for class {ClassId} by user {UserId}",
            invitation.InvitationId,
            classId,
            userId);

        return Map(invitation);
    }

    private async Task<string> GenerateUniqueInviteCodeAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MaxGenerateAttempts; attempt++)
        {
            var code = tokenGenerator.GenerateNumericCode(InviteCodeLength);
            if (!await classRepository.InviteCodeExistsAsync(code, cancellationToken))
            {
                return code;
            }
        }

        throw new ConflictException("Could not generate a unique invitation code. Please try again.");
    }

    private async Task<string> GenerateUniqueInviteTokenAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MaxGenerateAttempts; attempt++)
        {
            var token = tokenGenerator.GenerateToken(InviteTokenByteLength);
            if (!await classRepository.InviteTokenExistsAsync(token, cancellationToken))
            {
                return token;
            }
        }

        throw new ConflictException("Could not generate a unique invitation token. Please try again.");
    }

    private static Guid RequireUserId(ICurrentUser currentUser)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        return currentUser.UserId.Value;
    }

    private ClassInvitationDto Map(ClassInvitation invitation)
        => new(
            invitation.InvitationId,
            invitation.ClassId,
            invitation.InviteCode,
            invitation.InviteToken,
            authLinkBuilder.BuildClassInvitationLink(invitation.InviteToken),
            invitation.MaxUses,
            invitation.UsedCount,
            invitation.ExpiresAt,
            invitation.IsActive,
            invitation.CreatedByUserId,
            invitation.CreatedAt);
}
