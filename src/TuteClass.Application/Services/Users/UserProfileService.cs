using TuteClass.Domain.Enums;
using FluentValidation;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Common.Time;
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
    IValidator<UpdateTeacherTeachingWindowInput> updateTeacherTeachingWindowValidator,
    IValidator<ChangeAvatarInput> changeAvatarValidator,
    IValidator<ChangePasswordInput> changePasswordValidator,
    ILogger<UserProfileService> logger) : IUserProfileService
{
    private const long MaxFileBytes = 5 * 1024 * 1024;
    private const string NoLocalPasswordCode = "Profile.NoLocalPassword";
    private const string IncorrectPasswordCode = "Profile.IncorrectPassword";
    private const string NotTeacherBankCode = "Profile.Bank.NotTeacher";
    private const string NotTeacherTeachingWindowCode = "Profile.TeachingWindow.NotTeacher";
    private const string AvatarTooLargeCode = "Profile.Avatar.TooLarge";
    private const string SessionNotFoundCode = "Profile.Session.NotFound";
    private const string MissingRefreshTokenCode = "Profile.MissingRefreshToken";

    public async Task<UserProfileDto> GetMyProfileAsync(CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId(currentUser);

        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        logger.LogInformation(
            "Profile loaded; RequestedByUserId={RequestedByUserId}, RoleName={RoleName}, Provider={Provider}, " +
            "HasTeacherProfile={HasTeacherProfile}, HasStudentProfile={HasStudentProfile}, HasAvatar={HasAvatar}, " +
            "HasTeachingWindow={HasTeachingWindow}, TeachingWindowStart={TeachingWindowStart}, TeachingWindowEnd={TeachingWindowEnd}",
            userId,
            user.Role.RoleName,
            user.Provider,
            user.TeacherProfile is not null,
            user.StudentProfile is not null,
            !string.IsNullOrWhiteSpace(user.AvatarUrl),
            user.TeacherProfile is not null,
            user.TeacherProfile is null
                ? null
                : TeachingTimeParser.ToApiString(user.TeacherProfile.TeachingWindowStart),
            user.TeacherProfile is null
                ? null
                : TeachingTimeParser.ToApiString(user.TeacherProfile.TeachingWindowEnd));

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

        logger.LogInformation(
            "Profile updated; RequestedByUserId={RequestedByUserId}, RoleName={RoleName}, " +
            "UpdatedStudentFields={UpdatedStudentFields}, HasPhone={HasPhone}",
            userId,
            user.Role.RoleName,
            user.StudentProfile is not null,
            user.Phone is not null);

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
            logger.LogWarning(
                "Teacher bank update rejected; RequestedByUserId={RequestedByUserId}, RoleName={RoleName}, Outcome={Outcome}",
                userId,
                user.Role.RoleName,
                NotTeacherBankCode);
            throw new BadRequestException("Only teachers can update bank account information.");
        }

        user.TeacherProfile.BankAccountNumber = Normalize(input.BankAccountNumber);
        user.TeacherProfile.BankName = TuitionBanks.Find(input.BankName)?.Bin;
        user.TeacherProfile.BankAccountHolderName = Normalize(input.BankAccountHolderName);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Teacher bank updated; RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, " +
            "HasBankAccountNumber={HasBankAccountNumber}, HasBankName={HasBankName}, HasAccountHolder={HasAccountHolder}",
            userId,
            user.TeacherProfile.TeacherId,
            user.TeacherProfile.BankAccountNumber is not null,
            user.TeacherProfile.BankName is not null,
            user.TeacherProfile.BankAccountHolderName is not null);

        return Map(user);
    }

    public async Task<UserProfileDto> UpdateTeacherTeachingWindowAsync(
        UpdateTeacherTeachingWindowInput input,
        CancellationToken cancellationToken = default)
    {
        await updateTeacherTeachingWindowValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var userId = RequireUserId(currentUser);

        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: false, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        if (user.TeacherProfile is null)
        {
            logger.LogWarning(
                "Teacher teaching window update rejected; RequestedByUserId={RequestedByUserId}, RoleName={RoleName}, Outcome={Outcome}",
                userId,
                user.Role.RoleName,
                NotTeacherTeachingWindowCode);
            throw new BadRequestException(
                "Only teachers can update the teaching window.",
                NotTeacherTeachingWindowCode);
        }

        TeachingTimeParser.TryParse(input.Start, out var start);
        TeachingTimeParser.TryParse(input.End, out var end);

        user.TeacherProfile.TeachingWindowStart = start;
        user.TeacherProfile.TeachingWindowEnd = end;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Teacher teaching window updated; RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, " +
            "TeachingWindowStart={TeachingWindowStart}, TeachingWindowEnd={TeachingWindowEnd}",
            userId,
            user.TeacherProfile.TeacherId,
            TeachingTimeParser.ToApiString(start),
            TeachingTimeParser.ToApiString(end));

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
            logger.LogWarning(
                "Avatar upload rejected; file too large. RequestedByUserId={RequestedByUserId}, " +
                "SizeBytes={SizeBytes}, Outcome={Outcome}",
                userId,
                input.Content.Length,
                AvatarTooLargeCode);
            throw new BadRequestException("Avatar file must be 5 MB or smaller.");
        }

        var user = await userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        var previousAvatar = user.AvatarUrl;
        long? sizeBytes = input.Content.CanSeek ? input.Content.Length : null;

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
                logger.LogWarning(
                    ex,
                    "Failed to delete previous avatar; RequestedByUserId={RequestedByUserId}, AvatarPath={AvatarPath}",
                    userId,
                    GetSafePublicPath(previousAvatar));
            }
        }

        logger.LogInformation(
            "Avatar upload completed; RequestedByUserId={RequestedByUserId}, SizeBytes={SizeBytes}, " +
            "ContentType={ContentType}, AvatarPath={AvatarPath}, ReplacedPrevious={ReplacedPrevious}",
            userId,
            sizeBytes,
            input.ContentType,
            GetSafePublicPath(avatarUrl),
            !string.IsNullOrWhiteSpace(previousAvatar));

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
            logger.LogWarning(
                "Password change rejected; no local password. RequestedByUserId={RequestedByUserId}, " +
                "Provider={Provider}, Outcome={Outcome}",
                userId,
                user.Provider,
                NoLocalPasswordCode);
            throw new BadRequestException(
                "This account has no local password (e.g. Google sign-in). Set a password first or use another sign-in method.");
        }

        if (!passwordHasher.Verify(input.CurrentPassword, user.PasswordHash))
        {
            logger.LogWarning(
                "Password change rejected; incorrect current password. RequestedByUserId={RequestedByUserId}, Outcome={Outcome}",
                userId,
                IncorrectPasswordCode);
            throw new BadRequestException("Current password is incorrect.");
        }

        user.PasswordHash = passwordHasher.Hash(input.NewPassword);
        user.PasswordChangeSuggested = false;

        if (string.IsNullOrWhiteSpace(input.CurrentRefreshToken))
        {
            logger.LogWarning(
                "Password change rejected; missing current refresh token. RequestedByUserId={RequestedByUserId}, Outcome={Outcome}",
                userId,
                MissingRefreshTokenCode);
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
            "Password changed; RequestedByUserId={RequestedByUserId}, RevokedOtherSessionCount={RevokedOtherSessionCount}, " +
            "ActiveSessionCountBefore={ActiveSessionCountBefore}",
            userId,
            revoked,
            activeTokens.Count);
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

        var sessions = tokens
            .Select(token => new UserSessionDto(
                token.RefreshTokenId,
                token.CreatedAt,
                token.ExpiresAt,
                token.CreatedByIp,
                currentHash is not null &&
                string.Equals(token.TokenHash, currentHash, StringComparison.Ordinal)))
            .ToList();

        logger.LogInformation(
            "Sessions listed; RequestedByUserId={RequestedByUserId}, SessionCount={SessionCount}, " +
            "HasCurrentMarker={HasCurrentMarker}, MarkedCurrentCount={MarkedCurrentCount}",
            userId,
            sessions.Count,
            currentHash is not null,
            sessions.Count(s => s.IsCurrent));

        return sessions;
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
            logger.LogWarning(
                "Session revoke rejected; RequestedByUserId={RequestedByUserId}, SessionId={SessionId}, Outcome={Outcome}",
                userId,
                sessionId,
                SessionNotFoundCode);
            throw new NotFoundException("Session", sessionId);
        }

        token.RevokedAt = utcNow;
        token.RevokedByIp = currentUser.IpAddress;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Session revoked; RequestedByUserId={RequestedByUserId}, SessionId={SessionId}",
            userId,
            sessionId);
    }

    public async Task RevokeOtherSessionsAsync(
        string currentRefreshToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(currentRefreshToken))
        {
            logger.LogWarning(
                "Revoke-other sessions rejected; missing refresh token. Outcome={Outcome}",
                MissingRefreshTokenCode);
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
            "Other sessions revoked; RequestedByUserId={RequestedByUserId}, RevokedCount={RevokedCount}, " +
            "ActiveSessionCountBefore={ActiveSessionCountBefore}",
            userId,
            revoked,
            tokens.Count);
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
        TeachingWindowDto? teachingWindow = null;
        if (user.TeacherProfile is { } teacher)
        {
            teacherBank = new TeacherBankDto(
                teacher.BankAccountNumber,
                TuitionBanks.Find(teacher.BankName)?.Bin ?? teacher.BankName,
                teacher.BankAccountHolderName);
            teachingWindow = new TeachingWindowDto(
                TeachingTimeParser.ToApiString(teacher.TeachingWindowStart),
                TeachingTimeParser.ToApiString(teacher.TeachingWindowEnd));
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
            studentProfile,
            teachingWindow,
            user.PasswordChangeSuggested);
    }

    private static string? Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string GetSafePublicPath(string imageUrl)
    {
        string publicPath;

        if (Uri.TryCreate(imageUrl, UriKind.Absolute, out var absoluteUri))
        {
            publicPath = absoluteUri.AbsolutePath;
        }
        else
        {
            var queryIndex = imageUrl.IndexOfAny(['?', '#']);
            publicPath = queryIndex >= 0 ? imageUrl[..queryIndex] : imageUrl;
        }

        return new string(publicPath
            .Where(character => !char.IsControl(character))
            .ToArray());
    }
}
