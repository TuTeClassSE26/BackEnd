using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Users.Commands.ChangeAvatar;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Features.Users.Commands.ChangeAvatar;

public sealed class ChangeAvatarCommandHandlerTests
{
    [Fact]
    public async Task Handle_UploadsAndUpdatesAvatarUrl()
    {
        var userId = Guid.NewGuid();
        var user = new User
        {
            UserId = userId,
            FullName = "A",
            Email = "a@test.com",
            AvatarUrl = "stub://old.png",
            Provider = "local",
            Role = new Role { RoleId = 3, RoleName = "Student" }
        };

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var storage = new Mock<IFileStorage>();
        storage
            .Setup(x => x.UploadAsync(It.IsAny<Stream>(), "new.png", "image/png", It.IsAny<CancellationToken>()))
            .ReturnsAsync("stub://new.png");

        var handler = new ChangeAvatarCommandHandler(
            users.Object,
            uow.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            storage.Object,
            NullLogger<ChangeAvatarCommandHandler>.Instance);

        await using var stream = new MemoryStream([1, 2, 3]);
        var result = await handler.Handle(
            new ChangeAvatarCommand(stream, "new.png", "image/png"),
            CancellationToken.None);

        result.AvatarUrl.Should().Be("stub://new.png");
        user.AvatarUrl.Should().Be("stub://new.png");
        storage.Verify(x => x.DeleteAsync("stub://old.png", It.IsAny<CancellationToken>()), Times.Once);
    }
}
