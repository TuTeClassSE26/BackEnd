using FluentValidation;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Common.Models;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Auth.Models;
using TuteClass.Domain.Entities.Users;
using RefreshTokenEntity = TuteClass.Domain.Entities.Users.RefreshToken;

namespace TuteClass.Application.Services.Auth;

public sealed class AuthService(
    IUserRepository userRepository,
    IUserTokenRepository userTokenRepository,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    ITokenService tokenService,
    ITokenHasher tokenHasher,
    ISecureTokenGenerator tokenGenerator,
    IDateTime dateTime,
    ICurrentUser currentUser,
    IEmailSender emailSender,
    IAuthLinkBuilder authLinkBuilder,
    IGoogleOAuthService googleOAuthService,
    IValidator<RegisterInput> registerValidator,
    IValidator<LoginInput> loginValidator,
    IValidator<RefreshTokenInput> refreshTokenValidator,
    IValidator<LogoutInput> logoutValidator,
    IValidator<RequestEmailVerificationInput> requestEmailVerificationValidator,
    IValidator<VerifyEmailInput> verifyEmailValidator,
    IValidator<ForgotPasswordInput> forgotPasswordValidator,
    IValidator<ResetPasswordInput> resetPasswordValidator,
    IValidator<GoogleLoginInput> googleLoginValidator,
    ILogger<AuthService> logger) : IAuthService
{
    private const int PasswordResetOtpExpiresInMinutes = 5;
    private const int EmailVerificationTokenExpiresInMinutes = 60;
    private const int EmailResendCooldownSeconds = 60;

    public async Task<RegisterResponseDto> RegisterAsync(
        RegisterInput input,
        CancellationToken cancellationToken = default)
    {
        await registerValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var normalizedEmail = input.Email.Trim().ToLowerInvariant();

        var existingUser = await userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (existingUser is not null)
        {
            logger.LogWarning("User registration rejected because the account already exists");
            throw new ConflictException("An account with this email address already exists.");
        }

        var requestedRoleName = string.IsNullOrWhiteSpace(input.Role) ? "Student" : input.Role.Trim();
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

        var hashedPassword = passwordHasher.Hash(input.Password);

        var user = new User
        {
            UserId = Guid.NewGuid(),
            RoleId = role.RoleId,
            FullName = input.FullName.Trim(),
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
        var emailVerification = await SendVerificationEmailAsync(user, cancellationToken);

        logger.LogInformation(
            "User registration completed for {UserId} with role {Role}",
            user.UserId,
            role.RoleName);

        return new RegisterResponseDto(
            user.UserId,
            user.FullName,
            user.Email,
            role.RoleName,
            user.EmailVerified,
            emailVerification.ExpiresAt,
            emailVerification.ResendAvailableAt,
            user.CreatedAt);
    }

    public async Task<AuthResponseDto> LoginAsync(
        LoginInput input,
        CancellationToken cancellationToken = default)
    {
        await loginValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var normalizedEmail = input.Email.Trim().ToLowerInvariant();

        var user = await userRepository.GetByEmailWithRoleAsync(normalizedEmail, cancellationToken);
        if (user is null || string.IsNullOrEmpty(user.PasswordHash) || !passwordHasher.Verify(input.Password, user.PasswordHash))
        {
            logger.LogWarning("Login attempt rejected due to invalid credentials");
            throw new UnauthorizedException("Invalid email or password.");
        }

        if (!user.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning(
                "Login rejected for {UserId} because account status is {Status}",
                user.UserId,
                user.Status);
            throw new UnauthorizedException(AccountMessages.Locked(user.Status), AccountMessages.LockedCode);
        }

        if (!user.EmailVerified)
        {
            logger.LogWarning("Login rejected for {UserId} because email is not verified", user.UserId);
            throw new UnauthorizedException("Email verification is required before login.");
        }

        var roleName = user.Role?.RoleName ?? "Student";
        var utcNow = dateTime.UtcNow;

        var isFirstLogin = await userRepository.TryMarkFirstLoginAsync(
            user.UserId,
            utcNow,
            cancellationToken);
        if (!isFirstLogin)
        {
            await userRepository.SetLastLoginAtAsync(user.UserId, utcNow, cancellationToken);
        }

        user.LastLoginAt = utcNow;

        var accessToken = tokenService.GenerateAccessToken(user, roleName);
        var rawRefreshToken = tokenService.GenerateRefreshToken();
        var refreshTokenHash = tokenService.HashRefreshToken(rawRefreshToken);

        var refreshTokenExpiresAt = utcNow.AddDays(tokenService.RefreshTokenExpirationDays);

        var refreshTokenEntity = new RefreshTokenEntity
        {
            RefreshTokenId = Guid.NewGuid(),
            UserId = user.UserId,
            TokenHash = refreshTokenHash,
            ExpiresAt = refreshTokenExpiresAt,
            CreatedByIp = currentUser.IpAddress
        };

        await userRepository.AddRefreshTokenAsync(refreshTokenEntity, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "User login completed for {UserId} with role {Role}, IsFirstLogin={IsFirstLogin}",
            user.UserId,
            roleName,
            isFirstLogin);

        return new AuthResponseDto(
            accessToken.Token,
            rawRefreshToken,
            accessToken.ExpiresAt,
            refreshTokenExpiresAt,
            new AuthUserDto(user.UserId, user.FullName, user.Email, roleName, isFirstLogin));
    }

    public async Task<AuthResponseDto> RefreshTokenAsync(
        RefreshTokenInput input,
        CancellationToken cancellationToken = default)
    {
        await refreshTokenValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var incomingHash = tokenService.HashRefreshToken(input.RefreshToken);

        var tokenEntity = await userRepository.GetRefreshTokenByHashAsync(incomingHash, cancellationToken);
        if (tokenEntity is null)
        {
            logger.LogDebug("Refresh token request rejected");
            throw new UnauthorizedException("Invalid refresh token.");
        }

        if (tokenEntity.RevokedAt is not null)
        {
            logger.LogDebug("Refresh token request rejected");
            throw new UnauthorizedException("Refresh token has been revoked.");
        }

        var utcNow = dateTime.UtcNow;
        if (tokenEntity.ExpiresAt <= utcNow)
        {
            logger.LogDebug("Refresh token request rejected");
            throw new UnauthorizedException("Refresh token has expired.");
        }

        var user = tokenEntity.User;
        if (user is null || user.IsDeleted || !user.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Refresh token request rejected because the user account is inactive or disabled");
            throw new UnauthorizedException(AccountMessages.Locked(user?.Status), AccountMessages.LockedCode);
        }

        var roleName = user.Role?.RoleName ?? "Student";

        var newAccessToken = tokenService.GenerateAccessToken(user, roleName);
        var newRawRefreshToken = tokenService.GenerateRefreshToken();
        var newRefreshTokenHash = tokenService.HashRefreshToken(newRawRefreshToken);

        var refreshTokenExpiresAt = utcNow.AddDays(tokenService.RefreshTokenExpirationDays);

        var newTokenEntity = new RefreshTokenEntity
        {
            RefreshTokenId = Guid.NewGuid(),
            UserId = user.UserId,
            TokenHash = newRefreshTokenHash,
            ExpiresAt = refreshTokenExpiresAt,
            CreatedByIp = currentUser.IpAddress
        };

        var rotationSucceeded = await userRepository.TryRotateRefreshTokenAsync(
            tokenEntity.RefreshTokenId,
            utcNow,
            currentUser.IpAddress,
            newRefreshTokenHash,
            newTokenEntity,
            cancellationToken);

        if (!rotationSucceeded)
        {
            logger.LogWarning("Refresh token rotation rejected because the token was already consumed");
            throw new UnauthorizedException("Refresh token has already been rotated or is no longer active.");
        }

        logger.LogInformation("Refresh token rotation completed for {UserId}", user.UserId);

        return new AuthResponseDto(
            newAccessToken.Token,
            newRawRefreshToken,
            newAccessToken.ExpiresAt,
            refreshTokenExpiresAt,
            new AuthUserDto(user.UserId, user.FullName, user.Email, roleName, IsFirstLogin: false));
    }

    public async Task LogoutAsync(LogoutInput input, CancellationToken cancellationToken = default)
    {
        await logoutValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var tokenHash = tokenService.HashRefreshToken(input.RefreshToken);

        var tokenEntity = await userRepository.GetRefreshTokenByHashAsync(tokenHash, cancellationToken);
        if (tokenEntity is not null && tokenEntity.RevokedAt is null)
        {
            tokenEntity.RevokedAt = dateTime.UtcNow;
            tokenEntity.RevokedByIp = currentUser.IpAddress;

            await unitOfWork.SaveChangesAsync(cancellationToken);

            logger.LogInformation("User logout completed for {UserId}", tokenEntity.UserId);
            return;
        }

        logger.LogDebug("Logout request completed for an inactive or unknown session");
    }

    public async Task<EmailVerificationResponseDto> RequestEmailVerificationAsync(
        RequestEmailVerificationInput input,
        CancellationToken cancellationToken = default)
    {
        await requestEmailVerificationValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var user = await userRepository.GetByEmailAsync(input.Email, cancellationToken);

        if (user is null || user.EmailVerified)
        {
            logger.LogInformation("Email verification requested for non-actionable email.");
            var utcNow = dateTime.UtcNow;
            return new EmailVerificationResponseDto(
                EmailVerificationTokenExpiresInMinutes,
                utcNow.AddMinutes(EmailVerificationTokenExpiresInMinutes),
                utcNow.AddSeconds(EmailResendCooldownSeconds));
        }

        var verification = await SendVerificationEmailAsync(user, cancellationToken);

        logger.LogInformation("Email verification token created for user {UserId}.", user.UserId);
        return new EmailVerificationResponseDto(
            EmailVerificationTokenExpiresInMinutes,
            verification.ExpiresAt,
            verification.ResendAvailableAt);
    }

    public async Task VerifyEmailAsync(VerifyEmailInput input, CancellationToken cancellationToken = default)
    {
        await verifyEmailValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var utcNow = dateTime.UtcNow;
        var tokenHash = tokenHasher.Hash(input.Token);
        var token = await userTokenRepository.GetActiveByHashAsync(
            tokenHash,
            UserTokenTypes.EmailVerification,
            utcNow,
            cancellationToken) ?? throw new BadRequestException("Email verification token is invalid or expired.");

        token.User.EmailVerified = true;
        token.UsedAt = utcNow;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Email verified for user {UserId}.", token.UserId);
    }

    public async Task<ForgotPasswordResponseDto> ForgotPasswordAsync(
        ForgotPasswordInput input,
        CancellationToken cancellationToken = default)
    {
        await forgotPasswordValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var user = await userRepository.GetByEmailAsync(input.Email, cancellationToken);

        var isGoogleOnlyAccount = user is not null &&
            user.Provider.Equals("Google", StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrEmpty(user.PasswordHash);

        if (user is null || isGoogleOnlyAccount)
        {
            logger.LogInformation("Password reset requested for a non-actionable account.");
            var now = dateTime.UtcNow;
            return new ForgotPasswordResponseDto(
                PasswordResetOtpExpiresInMinutes,
                now.AddMinutes(PasswordResetOtpExpiresInMinutes),
                now.AddSeconds(EmailResendCooldownSeconds));
        }

        var utcNow = dateTime.UtcNow;
        var activePasswordResetToken = await GetCooldownTokenAsync(
            user.UserId,
            UserTokenTypes.PasswordReset,
            utcNow,
            cancellationToken);

        if (activePasswordResetToken is not null)
        {
            logger.LogInformation("Password reset OTP resend skipped during cooldown for user {UserId}.", user.UserId);
            return new ForgotPasswordResponseDto(
                PasswordResetOtpExpiresInMinutes,
                activePasswordResetToken.ExpiresAt,
                GetResendAvailableAt(activePasswordResetToken));
        }

        var expiresAt = utcNow.AddMinutes(PasswordResetOtpExpiresInMinutes);
        var resendAvailableAt = utcNow.AddSeconds(EmailResendCooldownSeconds);
        await userTokenRepository.RevokeActiveTokensAsync(
            user.UserId,
            UserTokenTypes.PasswordReset,
            utcNow,
            cancellationToken);

        var rawToken = tokenGenerator.GenerateNumericCode();
        var token = UserToken.Create(
            user.UserId,
            UserTokenTypes.PasswordReset,
            tokenHasher.Hash(rawToken),
            expiresAt);

        await userTokenRepository.AddAsync(token, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await emailSender.SendAsync(
            new EmailMessage(
                [new EmailRecipient(user.Email, user.FullName)],
                "Reset your TuteClass password",
                $"<p>Hi {user.FullName},</p><p>Use this OTP to reset your password:</p><p><strong>{rawToken}</strong></p><p>This code expires in {PasswordResetOtpExpiresInMinutes} minutes.</p>",
                $"Use this OTP to reset your password: {rawToken}. This code expires in {PasswordResetOtpExpiresInMinutes} minutes."),
            cancellationToken);

        logger.LogInformation("Password reset token created for user {UserId}.", user.UserId);
        return new ForgotPasswordResponseDto(PasswordResetOtpExpiresInMinutes, expiresAt, resendAvailableAt);
    }

    public async Task ResetPasswordAsync(
        ResetPasswordInput input,
        CancellationToken cancellationToken = default)
    {
        await resetPasswordValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var utcNow = dateTime.UtcNow;
        var tokenHash = tokenHasher.Hash(input.Otp);
        var token = await userTokenRepository.GetActiveByHashAsync(
            tokenHash,
            UserTokenTypes.PasswordReset,
            utcNow,
            cancellationToken);

        if (token is null)
        {
            logger.LogWarning(
                "Password reset request rejected because the recovery token is invalid or unavailable");
            throw new BadRequestException("Password reset token is invalid or expired.");
        }

        var isGoogleOnlyAccount =
            token.User.Provider.Equals("Google", StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrEmpty(token.User.PasswordHash);

        if (isGoogleOnlyAccount)
        {
            logger.LogWarning(
                "Password reset rejected for {UserId} because local credentials are unavailable",
                token.UserId);
            throw new BadRequestException("Password reset token is invalid or expired.");
        }

        var newPasswordHash = passwordHasher.Hash(input.NewPassword);
        var resetSucceeded = await userTokenRepository.TryResetPasswordAsync(
            token.UserTokenId,
            tokenHash,
            newPasswordHash,
            utcNow,
            currentUser.IpAddress,
            cancellationToken);

        if (!resetSucceeded)
        {
            logger.LogWarning(
                "Password reset request rejected because the recovery token was already consumed");
            throw new BadRequestException("Password reset token is invalid or expired.");
        }

        logger.LogInformation("Password reset completed for {UserId}", token.UserId);
    }

    public async Task<AuthResponseDto> GoogleLoginAsync(
        GoogleLoginInput input,
        CancellationToken cancellationToken = default)
    {
        await googleLoginValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var googleUser = await googleOAuthService.VerifyIdTokenAsync(input.IdToken, cancellationToken);
        if (!googleUser.EmailVerified)
        {
            throw new UnauthorizedException("Google account email must be verified before login.");
        }

        var normalizedEmail = googleUser.Email.Trim().ToLowerInvariant();

        var user = await userRepository.GetByGoogleIdAsync(googleUser.GoogleId, cancellationToken)
                   ?? await userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

        var utcNow = dateTime.UtcNow;
        Role role;
        bool isFirstLogin;

        if (user is null)
        {
            var requestedRoleName = string.IsNullOrWhiteSpace(input.Role) ? "Student" : input.Role.Trim();
            role = await userRepository.GetRoleByNameAsync(requestedRoleName, cancellationToken)
                ?? throw new BadRequestException($"{requestedRoleName} role was not found.");

            var isTeacher = role.RoleName.Equals("Teacher", StringComparison.OrdinalIgnoreCase);

            isFirstLogin = true;
            user = new User
            {
                RoleId = role.RoleId,
                FullName = string.IsNullOrWhiteSpace(googleUser.FullName) ? normalizedEmail : googleUser.FullName,
                Email = normalizedEmail,
                GoogleId = googleUser.GoogleId,
                Provider = "Google",
                EmailVerified = true,
                AvatarUrl = googleUser.AvatarUrl,
                Status = "Active",
                LastLoginAt = utcNow,
                Role = role
            };

            if (isTeacher)
            {
                user.TeacherProfile = new TeacherProfile { UserId = user.UserId };
            }
            else
            {
                user.StudentProfile = new StudentProfile { UserId = user.UserId };
            }

            await userRepository.AddAsync(user, cancellationToken);
            logger.LogInformation("Created Google user {UserId} with role {Role}.", user.UserId, role.RoleName);
        }
        else
        {
            if (!user.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedException(AccountMessages.Locked(user.Status), AccountMessages.LockedCode);
            }

            role = await userRepository.GetRoleByIdAsync(user.RoleId, cancellationToken)
                ?? throw new BadRequestException("User role was not found.");

            if (string.IsNullOrWhiteSpace(user.GoogleId))
            {
                user.GoogleId = googleUser.GoogleId;
            }

            user.Provider = string.IsNullOrWhiteSpace(user.Provider) ? "Google" : user.Provider;
            user.EmailVerified = true;
            user.AvatarUrl ??= googleUser.AvatarUrl;
            user.Role = role;

            isFirstLogin = await userRepository.TryMarkFirstLoginAsync(
                user.UserId,
                utcNow,
                cancellationToken);
            if (!isFirstLogin)
            {
                await userRepository.SetLastLoginAtAsync(user.UserId, utcNow, cancellationToken);
            }

            user.LastLoginAt = utcNow;
        }

        var accessToken = tokenService.GenerateAccessToken(user, role.RoleName);
        var rawRefreshToken = tokenService.GenerateRefreshToken();
        var refreshTokenHash = tokenService.HashRefreshToken(rawRefreshToken);
        var refreshTokenExpiresAt = utcNow.AddDays(tokenService.RefreshTokenExpirationDays);

        await userRepository.AddRefreshTokenAsync(
            new RefreshTokenEntity
            {
                RefreshTokenId = Guid.NewGuid(),
                UserId = user.UserId,
                TokenHash = refreshTokenHash,
                ExpiresAt = refreshTokenExpiresAt,
                CreatedByIp = currentUser.IpAddress
            },
            cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new AuthResponseDto(
            accessToken.Token,
            rawRefreshToken,
            accessToken.ExpiresAt,
            refreshTokenExpiresAt,
            new AuthUserDto(user.UserId, user.FullName, user.Email, role.RoleName, isFirstLogin));
    }

    private async Task<OneTimeCredentialDelivery> SendVerificationEmailAsync(User user, CancellationToken cancellationToken)
    {
        var utcNow = dateTime.UtcNow;
        var activeVerificationToken = await GetCooldownTokenAsync(
            user.UserId,
            UserTokenTypes.EmailVerification,
            utcNow,
            cancellationToken);

        if (activeVerificationToken is not null)
        {
            logger.LogInformation("Email verification resend skipped during cooldown for user {UserId}.", user.UserId);
            return new OneTimeCredentialDelivery(
                activeVerificationToken.ExpiresAt,
                GetResendAvailableAt(activeVerificationToken));
        }

        var expiresAt = utcNow.AddMinutes(EmailVerificationTokenExpiresInMinutes);
        var resendAvailableAt = utcNow.AddSeconds(EmailResendCooldownSeconds);
        await userTokenRepository.RevokeActiveTokensAsync(
            user.UserId,
            UserTokenTypes.EmailVerification,
            utcNow,
            cancellationToken);

        var rawToken = tokenGenerator.GenerateToken();
        var token = UserToken.Create(
            user.UserId,
            UserTokenTypes.EmailVerification,
            tokenHasher.Hash(rawToken),
            expiresAt);

        await userTokenRepository.AddAsync(token, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var link = authLinkBuilder.BuildEmailVerificationLink(rawToken);
        await emailSender.SendAsync(
            new EmailMessage(
                [new EmailRecipient(user.Email, user.FullName)],
                "Verify your TuteClass email",
                $"<p>Hi {user.FullName},</p><p>Please verify your email by opening this link:</p><p><a href=\"{link}\">Verify email</a></p><p>This verification link expires in {EmailVerificationTokenExpiresInMinutes} minutes.</p>",
                $"Please verify your email: {link}. This verification link expires in {EmailVerificationTokenExpiresInMinutes} minutes."),
            cancellationToken);

        return new OneTimeCredentialDelivery(expiresAt, resendAvailableAt);
    }

    private async Task<UserToken?> GetCooldownTokenAsync(
        Guid userId,
        string tokenType,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var cooldownThreshold = utcNow.AddSeconds(-EmailResendCooldownSeconds);
        var activeTokens = await userTokenRepository.GetActiveTokensAsync(userId, tokenType, utcNow, cancellationToken);

        return activeTokens
            .Where(token => token.CreatedAt > cooldownThreshold)
            .OrderByDescending(token => token.CreatedAt)
            .FirstOrDefault();
    }

    private static DateTime GetResendAvailableAt(UserToken token) =>
        token.CreatedAt.AddSeconds(EmailResendCooldownSeconds);

    private sealed record OneTimeCredentialDelivery(DateTime ExpiresAt, DateTime ResendAvailableAt);
}
