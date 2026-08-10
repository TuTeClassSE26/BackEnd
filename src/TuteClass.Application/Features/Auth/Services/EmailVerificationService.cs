using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Common.Models;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Features.Auth.Services;

public sealed class EmailVerificationService(
    IUserTokenRepository userTokenRepository,
    IUnitOfWork unitOfWork,
    ISecureTokenGenerator tokenGenerator,
    ITokenHasher tokenHasher,
    IDateTime dateTime,
    IEmailSender emailSender,
    IAuthLinkBuilder authLinkBuilder) : IEmailVerificationService
{
    public async Task SendVerificationEmailAsync(User user, CancellationToken cancellationToken = default)
    {
        var utcNow = dateTime.UtcNow;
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
            utcNow.AddHours(1));

        await userTokenRepository.AddAsync(token, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var link = authLinkBuilder.BuildEmailVerificationLink(rawToken);
        await emailSender.SendAsync(
            new EmailMessage(
                [new EmailRecipient(user.Email, user.FullName)],
                "Verify your TuteClass email",
                $"<p>Hi {user.FullName},</p><p>Please verify your email by opening this link:</p><p><a href=\"{link}\">Verify email</a></p>",
                $"Please verify your email: {link}"),
            cancellationToken);
    }
}
