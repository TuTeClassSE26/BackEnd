using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Auth.Commands.RequestEmailVerification;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.RequestEmailVerification;

public sealed class RequestEmailVerificationCommandHandlerTests
{
    [Fact]
    public async Task Handle_UserDoesNotExist_DoesNotSendVerificationEmail()
    {
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByEmailAsync("missing@test.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var verification = new Mock<IEmailVerificationService>();
        var handler = CreateHandler(users.Object, verification.Object);

        await handler.Handle(new RequestEmailVerificationCommand("missing@test.com"), CancellationToken.None);

        verification.Verify(
            x => x.SendVerificationEmailAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_VerifiedUser_DoesNotSendVerificationEmail()
    {
        var user = new User
        {
            UserId = Guid.NewGuid(),
            FullName = "Student",
            Email = "student@test.com",
            EmailVerified = true
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByEmailAsync(user.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var verification = new Mock<IEmailVerificationService>();
        var handler = CreateHandler(users.Object, verification.Object);

        await handler.Handle(new RequestEmailVerificationCommand(user.Email), CancellationToken.None);

        verification.Verify(
            x => x.SendVerificationEmailAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_UnverifiedUser_SendsVerificationEmail()
    {
        var user = new User
        {
            UserId = Guid.NewGuid(),
            FullName = "Student",
            Email = "student@test.com",
            EmailVerified = false
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByEmailAsync(user.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var verification = new Mock<IEmailVerificationService>();
        var handler = CreateHandler(users.Object, verification.Object);

        await handler.Handle(new RequestEmailVerificationCommand(user.Email), CancellationToken.None);

        verification.Verify(
            x => x.SendVerificationEmailAsync(user, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private static RequestEmailVerificationCommandHandler CreateHandler(
        IUserRepository users,
        IEmailVerificationService verification)
    {
        return new RequestEmailVerificationCommandHandler(
            users,
            verification,
            NullLogger<RequestEmailVerificationCommandHandler>.Instance);
    }
}
