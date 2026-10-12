using TuteClass.Application.Services.Materials.Models;
using TuteClass.Application.Services.Materials.Validators;
﻿using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Materials;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Materials;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Services.Materials;

public sealed partial class MaterialServiceTests : IDisposable
{
    private readonly ApplicationDbContext db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly Mock<ICurrentUser> current = new();
    private readonly Mock<IUserRepository> users = new();
    private readonly Mock<IScheduleRepository> schedules = new();
    private readonly Mock<IClassRepository> classes = new();
    private readonly Mock<IObjectStorageService> storage = new();
    private readonly User teacher;
    private readonly User student;
    private readonly ClassSession first;
    private readonly ClassSession second;
    private readonly MaterialService service;
    private readonly Dictionary<string, byte[]> files = new();

    public MaterialServiceTests()
    {
        teacher = new User { Role = new Role { RoleName = "Teacher" } };
        teacher.TeacherProfile = new TeacherProfile { User = teacher };
        student = new User { Role = new Role { RoleName = "Student" } };
        student.StudentProfile = new StudentProfile { User = student };
        var room = new ClassEntity { Teacher = teacher.TeacherProfile, TeacherId = teacher.TeacherProfile.TeacherId };
        room.ClassStudents.Add(new ClassStudent { Class = room, Student = student.StudentProfile, Status = "Active" });
        first = new ClassSession { Class = room, ClassId = room.ClassId };
        second = new ClassSession { Class = room, ClassId = room.ClassId };
        db.AddRange(teacher, student, room, first, second);
        db.SaveChanges();
        current.SetupGet(x => x.IsAuthenticated).Returns(true);
        Login(teacher);
        users.Setup(x => x.GetByIdWithProfilesAsync(It.IsAny<Guid>(), true, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, bool _, CancellationToken _) => id == teacher.UserId ? teacher : student);
        schedules.Setup(x => x.GetSessionWithDetailsAsync(It.IsAny<Guid>(), true, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, bool _, CancellationToken _) => id == first.SessionId ? first : id == second.SessionId ? second : null);
        classes.Setup(x => x.ActiveEnrollmentExistsAsync(room.ClassId, student.StudentProfile.StudentId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        classes.Setup(x => x.GetActiveStudentUserIdsForClassAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<Guid>());
        var notifications = new Mock<INotificationOutboxWriter>();
        notifications.Setup(x => x.EnqueueAsync(It.IsAny<NotificationOutboxEnqueueCommand>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        storage.Setup(x => x.UploadAsync(It.IsAny<Stream>(), "test", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (Stream content, string _, string key, string _, CancellationToken ct) => {
                using var copy = new MemoryStream(); await content.CopyToAsync(copy, ct); files[key] = copy.ToArray(); return key;
            });
        storage.Setup(x => x.DownloadAsync("test", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string key, CancellationToken _) => new MemoryStream(files[key]));
        service = new MaterialService(new MaterialRepository(db), schedules.Object, classes.Object, users.Object, current.Object,
            db, storage.Object, Options.Create(new ObjectStorageOptions { BucketName = "test" }), NullLogger<MaterialService>.Instance, new MaterialTitleValidator(), new MaterialFilterValidator(), new MaterialLinkValidator(new MaterialTitleValidator()), notifications.Object);
    }
    private void Login(User user) => current.SetupGet(x => x.UserId).Returns(user.UserId);
    private Task<MaterialDto> Upload(Guid? session = null) => service.UploadAsync("docs", "bài học.pdf", new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.7 test")), session, default);

    [Fact]
    public async Task UploadReuseDetach_KeepsLibraryFileAndOtherSession_AndDownloadsOriginalBytes()
    {
        var material = await Upload(first.SessionId);
        (await service.ListAsync("docs", null, 1, default)).Items.Should().ContainSingle();
        await service.AttachAsync(second.SessionId, material.MaterialId, default);
        await service.AttachAsync(second.SessionId, material.MaterialId, default);
        await service.DetachAsync(first.SessionId, material.MaterialId, default);
        (await service.ListSessionAsync(first.SessionId, default)).Should().BeEmpty();
        (await service.ListSessionAsync(second.SessionId, default)).Should().ContainSingle();
        (await service.ListAsync("docs", null, 1, default)).Items.Should().ContainSingle();
        files.Should().ContainSingle();
        Login(student);
        var download = await service.DownloadAsync(material.MaterialId, default);
        using var reader = new StreamReader(download.Content);
        (await reader.ReadToEndAsync()).Should().Be("%PDF-1.7 test");
        download.FileName.Should().Be("bài học.pdf");
    }

    [Fact]
    public async Task StudentCannotUploadListPrivateLibraryOrDetach()
    {
        var material = await Upload(first.SessionId);
        Login(student);
        await FluentActions.Awaiting(() => Upload(first.SessionId)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => service.ListAsync(null, null, 1, default)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => service.DetachAsync(first.SessionId, material.MaterialId, default)).Should().ThrowAsync<ForbiddenException>();
        (await service.ListSessionAsync(first.SessionId, default)).Should().ContainSingle();
    }

    [Fact]
    public async Task UnsharedAndDetachedFilesCannotBeDownloadedByStudent()
    {
        var privateFile = await Upload();
        var shared = await Upload(first.SessionId);
        await service.DetachAsync(first.SessionId, shared.MaterialId, default);
        Login(student);
        await FluentActions.Awaiting(() => service.DownloadAsync(privateFile.MaterialId, default)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => service.DownloadAsync(shared.MaterialId, default)).Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task InactiveEnrollmentCannotDownload()
    {
        var material = await Upload(first.SessionId);
        var enrollment = await db.ClassStudents.SingleAsync();
        enrollment.Status = "Inactive";
        await db.SaveChangesAsync();
        Login(student);
        await FluentActions.Awaiting(() => service.DownloadAsync(material.MaterialId, default)).Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task OtherTeacherCannotAttachOrDownloadPrivateFile()
    {
        var material = await Upload(first.SessionId);
        var stranger = new User { TeacherProfile = new TeacherProfile() };
        users.Setup(x => x.GetByIdWithProfilesAsync(stranger.UserId, true, It.IsAny<CancellationToken>())).ReturnsAsync(stranger);
        Login(stranger);
        await FluentActions.Awaiting(() => service.AttachAsync(first.SessionId, material.MaterialId, default)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => service.DownloadAsync(material.MaterialId, default)).Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task LibraryDeletionBlockedWhileUsed_RenameAndDeleteAfterDetach()
    {
        var material = await Upload(first.SessionId);
        await FluentActions.Awaiting(() => service.DeleteAsync(material.MaterialId, default)).Should().ThrowAsync<ConflictException>();
        await service.RenameAsync(material.MaterialId, "Tên mới", default);
        (await service.ListAsync("docs", "Tên mới", 1, default)).TotalCount.Should().Be(1);
        await service.DetachAsync(first.SessionId, material.MaterialId, default);
        await service.DeleteAsync(material.MaterialId, default);
        (await service.ListAsync("docs", null, 1, default)).TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task LinksRejectUnsafeScheme_AndAreStoredInLibraryAndSession()
    {
        await FluentActions.Awaiting(() => service.AddLinkAsync("bad", "javascript:alert(1)", first.SessionId, default)).Should().ThrowAsync<TuteClass.Application.Common.Exceptions.ValidationException>();
        var link = await service.AddLinkAsync("Video bài giảng", "https://example.com/lesson", first.SessionId, default);
        link.Link.Should().Be("https://example.com/lesson");
        (await service.ListSessionAsync(first.SessionId, default)).Should().ContainSingle();
        (await service.ListAsync("links", null, 1, default)).Items.Should().ContainSingle();
    }

    [Theory]
    [InlineData("media", "lesson.pdf", "%PDF-1.7")]
    [InlineData("docs", "lesson.exe", "MZ")]
    [InlineData("docs", "lesson.pdf", "not a PDF")]
    [InlineData("media", "photo.png", "not an image")]
    [InlineData("docs", "lesson.docx", "PKbroken")]
    public void InvalidFileGroupOrSignatureRejected(string kind, string name, string content)
        => FluentActions.Invoking(() => MaterialFileRules.Validate(kind, name, Encoding.ASCII.GetBytes(content))).Should().Throw<BadRequestException>();

    public void Dispose() => db.Dispose();
}

