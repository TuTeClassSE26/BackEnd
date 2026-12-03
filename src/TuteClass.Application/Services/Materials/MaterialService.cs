using FluentValidation;
using TuteClass.Application.Services.Materials.Models;
using TuteClass.Application.Common.Validation;
﻿using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Domain.Entities.Materials;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Entities.Schedules;

namespace TuteClass.Application.Services.Materials;

public sealed partial class MaterialService(IMaterialRepository materials, IScheduleRepository schedules,
    IClassRepository classes, IUserRepository users, ICurrentUser current, IUnitOfWork uow,
    IObjectStorageService storage, IOptions<ObjectStorageOptions> storageOptions, ILogger<MaterialService> logger,
    IValidator<MaterialTitleInput> titleValidator, IValidator<MaterialFilterInput> filterValidator,
    IValidator<MaterialLinkInput> linkValidator, INotificationOutboxWriter notifications) : IMaterialService
{
    private async Task<User> UserAsync(CancellationToken ct)
    {
        if (!current.IsAuthenticated || current.UserId is null) throw new UnauthorizedException();
        return await users.GetByIdWithProfilesAsync(current.UserId.Value, true, ct) ?? throw new UnauthorizedException();
    }
    private async Task<User> TeacherAsync(CancellationToken ct)
    {
        var user = await UserAsync(ct);
        if (user.TeacherProfile is null) throw new ForbiddenException("Chỉ giáo viên được quản lý kho tài liệu.");
        return user;
    }
    private async Task<ClassSession> SessionAsync(Guid id, User user, bool manage, CancellationToken ct)
    {
        var session = await schedules.GetSessionWithDetailsAsync(id, true, ct) ?? throw new NotFoundException("Buổi học không tồn tại.");
        if (user.TeacherProfile?.TeacherId == session.Class.TeacherId) return session;
        if (!manage && user.StudentProfile != null && await classes.ActiveEnrollmentExistsAsync(session.ClassId, user.StudentProfile.StudentId, ct))
            return session;
        throw new ForbiddenException("Bạn không có quyền truy cập tài liệu của buổi học này.");
    }
    private async Task<LearningMaterial> OwnedAsync(Guid id, CancellationToken ct)
    {
        var user = await TeacherAsync(ct);
        var material = await materials.GetAsync(id, ct) ?? throw new NotFoundException("Tài liệu không tồn tại.");
        if (material.UploadedByUserId != user.UserId) throw new ForbiddenException("Bạn không sở hữu tài liệu này.");
        return material;
    }
    private async Task<string> TitleAsync(string title, CancellationToken ct)
    {
        await titleValidator.ValidateAndThrowAppAsync(new MaterialTitleInput(title), ct);
        return title.Trim();
    }
    private static MaterialDto Map(LearningMaterial x) => new(x.MaterialId, x.Title, x.FileName, x.MaterialType, x.FileSize, x.CreatedAt, x.MaterialType == "links" ? x.FileUrl : null, x.FolderId);
    public async Task<MaterialPage> ListAsync(string? kind, string? search, int page, CancellationToken ct)
    {
        var user = await TeacherAsync(ct);
        await filterValidator.ValidateAndThrowAppAsync(new MaterialFilterInput(kind, search, page), ct);
        var result = await materials.ListAsync(user.UserId, kind, search?.Trim(), page, ct);
        return new(result.Items.Select(Map).ToList(), result.Total);
    }
    public async Task<IReadOnlyList<MaterialDto>> ListSessionAsync(Guid sessionId, CancellationToken ct)
    {
        await SessionAsync(sessionId, await UserAsync(ct), false, ct);
        return (await materials.ListSessionAsync(sessionId, ct)).Select(Map).ToList();
    }
    public async Task<IReadOnlyList<StudentSharedMaterialDto>> ListForStudentAsync(Guid? classId, CancellationToken ct)
    {
        var user = await UserAsync(ct);
        if (user.StudentProfile is null) throw new ForbiddenException("Chỉ học sinh được xem tài liệu của lớp.");
        if (classId is Guid requested && !await classes.ActiveEnrollmentExistsAsync(requested, user.StudentProfile.StudentId, ct))
            throw new ForbiddenException("Bạn không có quyền xem tài liệu của lớp học này.");
        return await materials.ListSharedWithStudentAsync(user.StudentProfile.StudentId, classId, ct);
    }
    public async Task<MaterialDto> UploadAsync(string? kind, string fileName, Stream file, Guid? sessionId, CancellationToken ct, Guid? folderId = null)
    {
        var user = await TeacherAsync(ct);
        var session = sessionId.HasValue ? await SessionAsync(sessionId.Value, user, true, ct) : null;
        var name = await TitleAsync(Path.GetFileName(fileName.Replace('\\', '/')), ct);
        // Teachers just upload; the file's own extension decides whether it is media or a document.
        kind = string.IsNullOrWhiteSpace(kind) ? MaterialFileRules.KindOf(name) : kind;
        var limit = MaterialFileRules.Limit(kind);
        if (folderId.HasValue) RequireFolder(await materials.FoldersAsync(user.UserId, ct), folderId.Value);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int count;
        while ((count = await file.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + count > limit) throw new BadRequestException(kind == "media" ? "Ảnh/video tối đa 100 MB." : "Tài liệu tối đa 25 MB.");
            await buffer.WriteAsync(chunk.AsMemory(0, count), ct);
        }
        var contentType = MaterialFileRules.Validate(kind, name, buffer.ToArray());
        var bucket = storageOptions.Value.BucketName;
        if (string.IsNullOrWhiteSpace(bucket)) throw new BadRequestException("Kho lưu file chưa được cấu hình.");
        var material = new LearningMaterial
        {
            Title = name, FileName = name, MaterialType = kind, FileSize = buffer.Length,
            ContentType = contentType, StorageBucket = bucket, UploadedByUserId = user.UserId, ClassId = session?.ClassId,
            FileUrl = $"materials/{user.UserId:N}/{Guid.NewGuid():N}{Path.GetExtension(name).ToLowerInvariant()}"
        };
        buffer.Position = 0;
        await storage.UploadAsync(buffer, bucket, material.FileUrl, contentType, ct);
        try
        {
            await SaveNewMaterialAsync(material, sessionId, folderId, ct);
        }
        catch
        {
            try { await storage.DeleteAsync(bucket, material.FileUrl, CancellationToken.None); }
            catch (Exception cleanup) { logger.LogWarning(cleanup, "Unable to clean orphan material {MaterialId}", material.MaterialId); }
            throw;
        }
        if (session is not null) await NotifySessionMaterialAsync(session, material, ct);
        return Map(material);
    }
    public async Task<MaterialDto> AddLinkAsync(string title, string url, Guid? sessionId, CancellationToken ct, Guid? folderId = null)
    {
        var user = await TeacherAsync(ct);
        var session = sessionId.HasValue ? await SessionAsync(sessionId.Value, user, true, ct) : null;
        await linkValidator.ValidateAndThrowAppAsync(new MaterialLinkInput(title, url), ct);
        var material = new LearningMaterial { Title = title.Trim(), MaterialType = "links", FileUrl = url.Trim(), UploadedByUserId = user.UserId, ClassId = session?.ClassId };
        await SaveNewMaterialAsync(material, sessionId, folderId, ct);
        if (session is not null) await NotifySessionMaterialAsync(session, material, ct);
        return Map(material);
    }
    public async Task AttachAsync(Guid sessionId, Guid materialId, CancellationToken ct)
    {
        var session = await SessionAsync(sessionId, await TeacherAsync(ct), true, ct);
        var material = await OwnedAsync(materialId, ct);
        if (await materials.GetAttachmentAsync(sessionId, materialId, ct) != null) return;
        materials.Attach(new SessionMaterial { SessionId = sessionId, MaterialId = materialId });
        await NotifySessionMaterialAsync(session, material, ct);
    }
    private async Task NotifySessionMaterialAsync(ClassSession session, LearningMaterial material, CancellationToken ct)
    {
        var studentUserIds = await classes.GetActiveStudentUserIdsForClassAsync(session.ClassId, ct);
        await notifications.EnqueueAsync(
            NotificationEvents.SessionMaterialAdded(
                session.SessionId,
                material.MaterialId,
                session.ClassId,
                material.Title,
                session.StartDateTime,
                session.EndDateTime,
                studentUserIds),
            ct);
        await uow.SaveChangesAsync(ct);
    }
    public async Task DetachAsync(Guid sessionId, Guid materialId, CancellationToken ct)
    {
        await SessionAsync(sessionId, await TeacherAsync(ct), true, ct);
        var link = await materials.GetAttachmentAsync(sessionId, materialId, ct);
        if (link == null) return;
        materials.Detach(link);
        await uow.SaveChangesAsync(ct);
    }
    public async Task<MaterialDownload> DownloadAsync(Guid id, CancellationToken ct)
    {
        var user = await UserAsync(ct);
        var material = await materials.GetAsync(id, ct) ?? throw new NotFoundException("Tài liệu không tồn tại.");
        if (material.UploadedByUserId != user.UserId && !await materials.CanReadAsync(id, user.UserId, ct))
            throw new ForbiddenException("Bạn không được phép tải tài liệu này.");
        if (material.MaterialType == "links" || string.IsNullOrWhiteSpace(material.StorageBucket))
            throw new BadRequestException("Tài liệu này không có file tải xuống.");
        var stream = await storage.DownloadAsync(material.StorageBucket, material.FileUrl, ct) ?? throw new NotFoundException("File không còn trong kho.");
        return new(stream, material.ContentType ?? "application/octet-stream", material.FileName ?? material.Title);
    }
    public async Task RenameAsync(Guid id, string title, CancellationToken ct)
    {
        var material = await OwnedAsync(id, ct);
        material.Title = await TitleAsync(title, ct);
        await uow.SaveChangesAsync(ct);
    }
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var material = await OwnedAsync(id, ct);
        if (await materials.IsAttachedAsync(id, ct)) throw new ConflictException("Tài liệu đang được dùng trong buổi học. Hãy gỡ khỏi các buổi học trước khi xóa khỏi kho.");
        material.IsDeleted = true;
        material.DeletedAt = DateTime.UtcNow;
        material.DeletedByUserId = current.UserId;
        await uow.SaveChangesAsync(ct);
    }
}

