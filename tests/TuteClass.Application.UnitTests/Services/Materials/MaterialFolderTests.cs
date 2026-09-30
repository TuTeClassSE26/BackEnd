using System.Text;
using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Services.Materials;

public sealed partial class MaterialServiceTests
{
    [Fact]
    public async Task FolderMoveAndDeletionPreserveSessionSharingAndFiles()
    {
        var parent = await service.CreateFolderAsync("Toán", null, default);
        var child = await service.CreateFolderAsync("Chương 1", parent.FolderId, default);
        var file = await Upload(first.SessionId);
        await service.MoveFileAsync(file.MaterialId, child.FolderId, default);
        (await service.LibraryAsync(child.FolderId, null, null, 1, default)).Files.Items.Should().ContainSingle();
        (await service.ListSessionAsync(first.SessionId, default)).Should().ContainSingle();
        await service.DeleteFolderAsync(parent.FolderId, default);
        var library = await service.LibraryAsync(null, null, null, 1, default);
        library.Folders.Single().ParentFolderId.Should().BeNull();
        await service.DeleteFolderAsync(child.FolderId, default);
        (await service.LibraryAsync(null, null, null, 1, default)).Files.Items.Should().ContainSingle();
        (await service.ListSessionAsync(first.SessionId, default)).Should().ContainSingle();
        files.Should().ContainSingle();
    }

    [Fact]
    public async Task FolderCyclesDuplicateNamesAndForeignDestinationsAreRejected()
    {
        var parent = await service.CreateFolderAsync("Toán", null, default);
        var child = await service.CreateFolderAsync("Bài học", parent.FolderId, default);
        await FluentActions.Awaiting(() => service.CreateFolderAsync(" TOÁN ", null, default)).Should().ThrowAsync<ConflictException>();
        await FluentActions.Awaiting(() => service.UpdateFolderAsync(parent.FolderId, "Toán", child.FolderId, default)).Should().ThrowAsync<BadRequestException>();
        await FluentActions.Awaiting(() => service.UpdateFolderAsync(parent.FolderId, "Toán", parent.FolderId, default)).Should().ThrowAsync<BadRequestException>();
        var stranger = new User { TeacherProfile = new TeacherProfile() };
        users.Setup(x => x.GetByIdWithProfilesAsync(stranger.UserId, true, It.IsAny<CancellationToken>())).ReturnsAsync(stranger);
        Login(stranger);
        await FluentActions.Awaiting(() => service.LibraryAsync(parent.FolderId, null, null, 1, default)).Should().ThrowAsync<NotFoundException>();
        await FluentActions.Awaiting(() => service.CreateFolderAsync("Private", parent.FolderId, default)).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task UploadIntoFolderAndMoveFolderKeepNamesAndFileContents()
    {
        var folder = await service.CreateFolderAsync("Ban đầu", null, default);
        var file = await service.UploadAsync("docs", "lesson.pdf", new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.7")), first.SessionId, default, folder.FolderId);
        file.FolderId.Should().Be(folder.FolderId);
        await service.UpdateFolderAsync(folder.FolderId, "Đã đổi tên", null, default);
        (await service.LibraryAsync(null, null, null, 1, default)).Folders.Single().Name.Should().Be("Đã đổi tên");
        (await service.LibraryAsync(null, null, null, 1, default)).Files.Items.Should().BeEmpty();
        // The session picker searches the entire library, across folders.
        (await service.ListAsync("docs", "lesson", 1, default)).Items.Should().ContainSingle();
        var stream = await service.DownloadAsync(file.MaterialId, default);
        using var reader = new StreamReader(stream.Content);
        (await reader.ReadToEndAsync()).Should().Be("%PDF-1.7");
    }

    [Fact]
    public async Task DeleteFolderWithConflictingChildNameDoesNotLoseContents()
    {
        var existing = await service.CreateFolderAsync("Chương", null, default);
        var parent = await service.CreateFolderAsync("Môn học", null, default);
        await service.CreateFolderAsync("Chương", parent.FolderId, default);
        await FluentActions.Awaiting(() => service.DeleteFolderAsync(parent.FolderId, default)).Should().ThrowAsync<ConflictException>();
        (await service.LibraryAsync(parent.FolderId, null, null, 1, default)).Folders.Should().HaveCount(3);
    }

    [Fact]
    public async Task StudentCannotManageFolders()
    {
        var folder = await service.CreateFolderAsync("Giáo viên", null, default);
        Login(student);
        await FluentActions.Awaiting(() => service.CreateFolderAsync("Học sinh", null, default)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => service.DeleteFolderAsync(folder.FolderId, default)).Should().ThrowAsync<ForbiddenException>();
    }
}
