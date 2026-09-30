using TuteClass.Application.Services.Materials.Models;
using TuteClass.Application.Common.Validation;
﻿using TuteClass.Application.Common.Exceptions;
using TuteClass.Domain.Entities.Materials;

namespace TuteClass.Application.Services.Materials;

public sealed partial class MaterialService
{
    private async Task SaveNewMaterialAsync(LearningMaterial material, Guid? sessionId, Guid? folderId, CancellationToken ct)
    {
        void Add()
        {
            material.FolderId = folderId;
            materials.Add(material);
            if (sessionId.HasValue) materials.Attach(new SessionMaterial { SessionId = sessionId.Value, MaterialId = material.MaterialId });
        }
        if (!folderId.HasValue) { Add(); await uow.SaveChangesAsync(ct); return; }
        await WriteLibraryAsync(async (owner, token) =>
        {
            RequireFolder(await materials.FoldersAsync(owner, token), folderId.Value);
            Add();
        }, ct);
    }
    private static MaterialFolder RequireFolder(IReadOnlyList<MaterialFolder> folders, Guid id)
        => folders.SingleOrDefault(x => x.FolderId == id) ?? throw new NotFoundException("Thư mục không tồn tại hoặc không thuộc kho của bạn.");
    private static MaterialFolderDto FolderDto(MaterialFolder folder) => new(folder.FolderId, folder.ParentFolderId, folder.Name);
    private static void CheckFolderName(IEnumerable<MaterialFolder> folders, string name, Guid? parent, Guid? except = null)
    {
        if (folders.Any(x => x.FolderId != except && x.ParentFolderId == parent && x.NormalizedName == name.Normalize().ToUpperInvariant()))
            throw new ConflictException("Đã có thư mục cùng tên tại vị trí này.");
    }
    private async Task WriteLibraryAsync(Func<Guid, CancellationToken, Task> action, CancellationToken ct)
    {
        var user = await TeacherAsync(ct);
        await uow.ExecuteInTransactionAsync(async token =>
        {
            await materials.LockOwnerAsync(user.UserId, token);
            await action(user.UserId, token);
            await uow.SaveChangesAsync(token);
        }, ct);
    }
    public async Task<MaterialLibraryDto> LibraryAsync(Guid? folderId, string? kind, string? search, int page, CancellationToken ct)
    {
        var user = await TeacherAsync(ct);
        await filterValidator.ValidateAndThrowAppAsync(new MaterialFilterInput(kind, search, page), ct);
        var folders = await materials.FoldersAsync(user.UserId, ct);
        if (folderId.HasValue) RequireFolder(folders, folderId.Value);
        var files = await materials.ListAsync(user.UserId, kind, search?.Trim(), page, ct, folderId, true);
        return new(folders.Select(FolderDto).ToList(), new(files.Items.Select(Map).ToList(), files.Total));
    }
    public async Task<MaterialFolderDto> CreateFolderAsync(string name, Guid? parentId, CancellationToken ct)
    {
        MaterialFolder? created = null;
        await WriteLibraryAsync(async (owner, token) =>
        {
            var folders = await materials.FoldersAsync(owner, token);
            if (parentId.HasValue) RequireFolder(folders, parentId.Value);
            name = (await TitleAsync(name, token)).Normalize();
            CheckFolderName(folders, name, parentId);
            created = new MaterialFolder { Name = name, NormalizedName = name.ToUpperInvariant(), OwnerId = owner, ParentFolderId = parentId };
            materials.AddFolder(created);
        }, ct);
        return FolderDto(created!);
    }
    public Task UpdateFolderAsync(Guid id, string name, Guid? parentId, CancellationToken ct)
        => WriteLibraryAsync(async (owner, token) =>
        {
            var folders = await materials.FoldersAsync(owner, token);
            var folder = RequireFolder(folders, id);
            var ancestor = parentId;
            var visited = new HashSet<Guid>();
            while (ancestor.HasValue)
            {
                if (ancestor.Value == id || !visited.Add(ancestor.Value))
                    throw new BadRequestException("Không thể chuyển thư mục vào chính nó hoặc thư mục con.");
                ancestor = RequireFolder(folders, ancestor.Value).ParentFolderId;
            }
            name = (await TitleAsync(name, token)).Normalize();
            CheckFolderName(folders, name, parentId, id);
            folder.Name = name;
            folder.NormalizedName = name.ToUpperInvariant();
            folder.ParentFolderId = parentId;
        }, ct);

    public Task DeleteFolderAsync(Guid id, CancellationToken ct)
        => WriteLibraryAsync(async (owner, token) =>
        {
            var folders = await materials.FoldersAsync(owner, token);
            var folder = RequireFolder(folders, id);
            var children = folders.Where(x => x.ParentFolderId == id).ToList();
            foreach (var child in children) CheckFolderName(folders, child.Name, folder.ParentFolderId, id);
            folder.IsDeleted = true;
            folder.DeletedAt = DateTime.UtcNow;
            folder.DeletedByUserId = owner;
            // Free the folder name before reparenting a child with the same name.
            await uow.SaveChangesAsync(token);
            foreach (var child in children) child.ParentFolderId = folder.ParentFolderId;
            foreach (var file in await materials.FolderFilesAsync(owner, id, token)) file.FolderId = folder.ParentFolderId;
        }, ct);

    public Task MoveFileAsync(Guid id, Guid? folderId, CancellationToken ct)
        => WriteLibraryAsync(async (owner, token) =>
        {
            var file = await OwnedAsync(id, token);
            if (folderId.HasValue) RequireFolder(await materials.FoldersAsync(owner, token), folderId.Value);
            file.FolderId = folderId;
        }, ct);
}
