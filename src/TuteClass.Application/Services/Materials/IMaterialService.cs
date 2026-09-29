namespace TuteClass.Application.Services.Materials;

public sealed record MaterialDto(Guid MaterialId, string Title, string? FileName, string Kind, long FileSize, DateTime CreatedAt, string? Link, Guid? FolderId = null);
public sealed record MaterialFolderDto(Guid FolderId, Guid? ParentFolderId, string Name);
public sealed record MaterialLibraryDto(IReadOnlyList<MaterialFolderDto> Folders, MaterialPage Files);
public sealed record MaterialPage(IReadOnlyList<MaterialDto> Items, int TotalCount);
public sealed record MaterialDownload(Stream Content, string ContentType, string FileName);
public interface IMaterialService
{
    Task<MaterialLibraryDto> LibraryAsync(Guid? folderId, string? kind, string? search, int page, CancellationToken ct);
    Task<MaterialFolderDto> CreateFolderAsync(string name, Guid? parentId, CancellationToken ct);
    Task UpdateFolderAsync(Guid id, string name, Guid? parentId, CancellationToken ct);
    Task DeleteFolderAsync(Guid id, CancellationToken ct);
    Task MoveFileAsync(Guid id, Guid? folderId, CancellationToken ct);
    Task<MaterialPage> ListAsync(string? kind, string? search, int page, CancellationToken ct);
    Task<IReadOnlyList<MaterialDto>> ListSessionAsync(Guid sessionId, CancellationToken ct);
    Task<MaterialDto> UploadAsync(string kind, string fileName, Stream file, Guid? sessionId, CancellationToken ct, Guid? folderId = null);
    Task<MaterialDto> AddLinkAsync(string title, string url, Guid? sessionId, CancellationToken ct, Guid? folderId = null);
    Task AttachAsync(Guid sessionId, Guid materialId, CancellationToken ct);
    Task DetachAsync(Guid sessionId, Guid materialId, CancellationToken ct);
    Task<MaterialDownload> DownloadAsync(Guid id, CancellationToken ct);
    Task RenameAsync(Guid id, string title, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
}

