using FluentValidation;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Users.Models;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Services.Users;

public sealed class UserProfileService(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IPasswordHasher passwordHasher,
    IDateTime dateTime,
    IFileStorage fileStorage,
    ITokenService tokenService,
    IValidator<UpdateMyProfileInput> updateMyProfileValidator,
    IValidator<UpdateTeacherBankInput> updateTeacherBankValidator,
    IValidator<ChangeAvatarInput> changeAvatarValidator,
    IValidator<ChangePasswordInput> changePasswordValidator,
    ILogger<UserProfileService> logger) : IUserProfileService
{
    private const long MaxFileBytes = 5 * 1024 * 1024;

    public async Task<UserProfileDto> GetMyProfileAsync(CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId(currentUser);

        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        return Map(user);
    }

    public async Task<UserProfileDto> UpdateMyProfileAsync(
        UpdateMyProfileInput input,
        CancellationToken cancellationToken = default)
    {
        await updateMyProfileValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var userId = RequireUserId(currentUser);

        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: false, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        user.FullName = input.FullName.Trim();
        user.Phone = string.IsNullOrWhiteSpace(input.Phone) ? null : input.Phone.Trim();

        if (user.StudentProfile is not null)
        {
            user.StudentProfile.DateOfBirth = input.DateOfBirth;
            user.StudentProfile.SchoolName = Normalize(input.SchoolName);
            user.StudentProfile.ParentName = Normalize(input.ParentName);
            user.StudentProfile.ParentPhone = Normalize(input.ParentPhone);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Map(user);
    }

    public async Task<UserProfileDto> UpdateTeacherBankAsync(
        UpdateTeacherBankInput input,
        CancellationToken cancellationToken = default)
    {
        await updateTeacherBankValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var userId = RequireUserId(currentUser);

        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: false, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        if (user.TeacherProfile is null)
        {
            throw new BadRequestException("Only teachers can update bank account information.");
        }

        user.TeacherProfile.BankAccountNumber = Normalize(input.BankAccountNumber);
        user.TeacherProfile.BankName = Normalize(input.BankName);
        user.TeacherProfile.BankAccountHolderName = Normalize(input.BankAccountHolderName);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Map(user);
    }

    public async Task<ChangeAvatarResult> ChangeAvatarAsync(
        ChangeAvatarInput input,
        CancellationToken cancellationToken = default)
    {
        await changeAvatarValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var userId = RequireUserId(currentUser);

        if (input.Content.CanSeek && input.Content.Length > MaxFileBytes)
        {
            throw new BadRequestException("Avatar file must be 5 MB or smaller.");
        }

        var user = await userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        var previousAvatar = user.AvatarUrl;

        var avatarUrl = await fileStorage.UploadAsync(
            input.Content,
            input.FileName,
            input.ContentType,
            subFolder: "avatars",
            cancellationToken: cancellationToken);

        user.AvatarUrl = avatarUrl;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(previousAvatar))
        {
            try
            {
                await fileStorage.DeleteAsync(previousAvatar, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to delete previous avatar {AvatarUrl} for user {UserId}", previousAvatar, userId);
            }
        }

        return new ChangeAvatarResult(avatarUrl);
    }

    public async Task ChangePasswordAsync(
        ChangePasswordInput input,
        CancellationToken cancellationToken = default)
    {
        await changePasswordValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var userId = RequireUserId(currentUser);

        var user = await userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        if (string.IsNullOrWhiteSpace(user.PasswordHash))
        {
            throw new BadRequestException(
                "This account has no local password (e.g. Google sign-in). Set a password first or use another sign-in method.");
        }

        if (!passwordHasher.Verify(input.CurrentPassword, user.PasswordHash))
        {
            throw new BadRequestException("Current password is incorrect.");
        }

        user.PasswordHash = passwordHasher.Hash(input.NewPassword);

        if (string.IsNullOrWhiteSpace(input.CurrentRefreshToken))
        {
            throw new BadRequestException("Current refresh token is required to keep this device signed in.");
        }

        var utcNow = dateTime.UtcNow;
        var currentHash = tokenService.HashRefreshToken(input.CurrentRefreshToken);
        var activeTokens = await userRepository.GetActiveRefreshTokensAsync(userId, utcNow, cancellationToken);
        var revoked = 0;

        foreach (var token in activeTokens)
        {
            if (string.Equals(token.TokenHash, currentHash, StringComparison.Ordinal))
            {
                continue;
            }

            token.RevokedAt = utcNow;
            token.RevokedByIp = currentUser.IpAddress;
            revoked++;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Password changed for user {UserId}; revoked {Count} other refresh token(s).",
            userId,
            revoked);
    }

    public async Task<IReadOnlyList<UserSessionDto>> GetMySessionsAsync(
        string? currentRefreshToken = null,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId(currentUser);
        var utcNow = dateTime.UtcNow;

        var tokens = await userRepository.GetActiveRefreshTokensAsync(userId, utcNow, cancellationToken);

        string? currentHash = null;
        if (!string.IsNullOrWhiteSpace(currentRefreshToken))
        {
            currentHash = tokenService.HashRefreshToken(currentRefreshToken);
        }

        return tokens
            .Select(token => new UserSessionDto(
                token.RefreshTokenId,
                token.CreatedAt,
                token.ExpiresAt,
                token.CreatedByIp,
                currentHash is not null &&
                string.Equals(token.TokenHash, currentHash, StringComparison.Ordinal)))
            .ToList();
    }

    public async Task RevokeSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId(currentUser);
        var utcNow = dateTime.UtcNow;

        var token = await userRepository.GetRefreshTokenByIdAsync(sessionId, cancellationToken);
        if (token is null ||
            token.UserId != userId ||
            token.RevokedAt is not null ||
            token.ExpiresAt <= utcNow)
        {
            throw new NotFoundException("Session", sessionId);
        }

        token.RevokedAt = utcNow;
        token.RevokedByIp = currentUser.IpAddress;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Revoked session {SessionId} for user {UserId}", sessionId, userId);
    }

    public async Task RevokeOtherSessionsAsync(
        string currentRefreshToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(currentRefreshToken))
        {
            throw new BadRequestException("Current refresh token is required to keep this device signed in.");
        }

        var userId = RequireUserId(currentUser);
        var utcNow = dateTime.UtcNow;
        var currentHash = tokenService.HashRefreshToken(currentRefreshToken);

        var tokens = await userRepository.GetActiveRefreshTokensAsync(userId, utcNow, cancellationToken);
        var revoked = 0;

        foreach (var token in tokens)
        {
            if (string.Equals(token.TokenHash, currentHash, StringComparison.Ordinal))
            {
                continue;
            }

            token.RevokedAt = utcNow;
            token.RevokedByIp = currentUser.IpAddress;
            revoked++;
        }

        if (revoked > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation(
            "Revoked {Count} other session(s) for user {UserId}",
            revoked,
            userId);
    }

    private static Guid RequireUserId(ICurrentUser currentUser)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        return currentUser.UserId.Value;
    }

    private static UserProfileDto Map(User user)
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

    private static string? Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
