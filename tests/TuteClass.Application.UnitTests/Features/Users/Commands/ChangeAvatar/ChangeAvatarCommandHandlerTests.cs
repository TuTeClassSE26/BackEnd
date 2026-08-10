using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Users.Commands.ChangeAvatar;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Features.Users.Commands.ChangeAvatar;

/// <summary>Unit tests cho ChangeAvatarCommandHandler (đổi avatar).</summary>
public sealed class ChangeAvatarCommandHandlerTests
{
    /// <summary>
    /// Trường hợp: chưa đăng nhập.
    /// Kết quả: UnauthorizedException.
    /// </summary>
    [Fact]
    public async Task Handle_Unauthenticated_ThrowsUnauthorized()
    {
        await using var stream = new MemoryStream([1, 2, 3]);
        var handler = CreateHandler(
            Mock.Of<IUserRepository>(),
            Mock.Of<IUnitOfWork>(),
            MockCurrentUser.CreateAnonymous().Object,
            Mock.Of<IFileStorage>());

        var act = () => handler.Handle(
            new ChangeAvatarCommand(stream, "a.png", "image/png"),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    /// <summary>
    /// Trường hợp: đã auth nhưng user không tồn tại.
    /// Kết quả: NotFoundException.
    /// </summary>
    [Fact]
    public async Task Handle_UserNotFound_ThrowsNotFound()
    {
        var userId = Guid.NewGuid();
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);

        await using var stream = new MemoryStream([1, 2, 3]);
        var handler = CreateHandler(
            users.Object,
            Mock.Of<IUnitOfWork>(),
            MockCurrentUser.CreateAuthenticated(userId).Object,
            Mock.Of<IFileStorage>());

        var act = () => handler.Handle(
            new ChangeAvatarCommand(stream, "a.png", "image/png"),
            CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    /// <summary>
    /// Trường hợp: file &gt; 5 MB (seekable stream).
    /// Kết quả: BadRequestException (message chứa "5 MB").
    /// </summary>
    [Fact]
    public async Task Handle_FileTooLarge_ThrowsBadRequest()
    {
        var userId = Guid.NewGuid();
        var oversized = new byte[(5 * 1024 * 1024) + 1];
        await using var stream = new MemoryStream(oversized);

        var handler = CreateHandler(
            Mock.Of<IUserRepository>(),
            Mock.Of<IUnitOfWork>(),
            MockCurrentUser.CreateAuthenticated(userId).Object,
            Mock.Of<IFileStorage>());

        var act = () => handler.Handle(
            new ChangeAvatarCommand(stream, "big.png", "image/png"),
            CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*5 MB*");
    }

    /// <summary>
    /// Trường hợp: happy path — đã có avatar cũ, upload file mới thành công.
    /// Kết quả: AvatarUrl = URL mới; DeleteAsync(avatar cũ) được gọi 1 lần.
    /// </summary>
    [Fact]
    public async Task Handle_UploadsAndUpdatesAvatarUrl()
    {
        var userId = Guid.NewGuid();
        var user = CreateUser(userId, "stub://old.png");

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var storage = new Mock<IFileStorage>();
        storage
            .Setup(x => x.UploadAsync(It.IsAny<Stream>(), "new.png", "image/png", It.IsAny<CancellationToken>()))
            .ReturnsAsync("stub://new.png");

        var handler = CreateHandler(
            users.Object,
            uow.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            storage.Object);

        await using var stream = new MemoryStream([1, 2, 3]);
        var result = await handler.Handle(
            new ChangeAvatarCommand(stream, "new.png", "image/png"),
            CancellationToken.None);

        result.AvatarUrl.Should().Be("stub://new.png");
        user.AvatarUrl.Should().Be("stub://new.png");
        storage.Verify(x => x.DeleteAsync("stub://old.png", It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Trường hợp: user chưa có AvatarUrl.
    /// Kết quả: upload OK; không gọi DeleteAsync.
    /// </summary>
    [Fact]
    public async Task Handle_NoPreviousAvatar_DoesNotDelete()
    {
        var userId = Guid.NewGuid();
        var user = CreateUser(userId, avatarUrl: null);

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var storage = new Mock<IFileStorage>();
        storage
            .Setup(x => x.UploadAsync(It.IsAny<Stream>(), "new.png", "image/png", It.IsAny<CancellationToken>()))
            .ReturnsAsync("stub://new.png");

        var handler = CreateHandler(
            users.Object,
            uow.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            storage.Object);

        await using var stream = new MemoryStream([1, 2, 3]);
        var result = await handler.Handle(
            new ChangeAvatarCommand(stream, "new.png", "image/png"),
            CancellationToken.None);

        result.AvatarUrl.Should().Be("stub://new.png");
        storage.Verify(x => x.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Trường hợp: upload OK nhưng DeleteAsync(avatar cũ) ném exception.
    /// Kết quả: vẫn trả AvatarUrl mới (best-effort delete); không fail toàn bộ use case.
    /// </summary>
    [Fact]
    public async Task Handle_DeletePreviousFails_StillReturnsNewUrl()
    {
        var userId = Guid.NewGuid();
        var user = CreateUser(userId, "stub://old.png");

        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var storage = new Mock<IFileStorage>();
        storage
            .Setup(x => x.UploadAsync(It.IsAny<Stream>(), "new.png", "image/png", It.IsAny<CancellationToken>()))
            .ReturnsAsync("stub://new.png");
        storage
            .Setup(x => x.DeleteAsync("stub://old.png", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("storage unavailable"));

        var handler = CreateHandler(
            users.Object,
            uow.Object,
            MockCurrentUser.CreateAuthenticated(userId).Object,
            storage.Object);

        await using var stream = new MemoryStream([1, 2, 3]);
        var result = await handler.Handle(
            new ChangeAvatarCommand(stream, "new.png", "image/png"),
            CancellationToken.None);

        result.AvatarUrl.Should().Be("stub://new.png");
        user.AvatarUrl.Should().Be("stub://new.png");
    }

    private static User CreateUser(Guid userId, string? avatarUrl) => new()
    {
        UserId = userId,
        FullName = "A",
        Email = "a@test.com",
        AvatarUrl = avatarUrl,
        Provider = "local",
        Role = new Role { RoleId = 3, RoleName = "Student" }
    };

    private static ChangeAvatarCommandHandler CreateHandler(
        IUserRepository users,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IFileStorage storage) =>
        new(users, uow, currentUser, storage, NullLogger<ChangeAvatarCommandHandler>.Instance);
}
