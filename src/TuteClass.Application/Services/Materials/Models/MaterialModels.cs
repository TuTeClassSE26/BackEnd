namespace TuteClass.Application.Services.Materials.Models;

public sealed record MaterialDto(Guid MaterialId, string Title, string? FileName, string Kind, long FileSize, DateTime CreatedAt, string? Link, Guid? FolderId = null);
public sealed record StudentSharedMaterialDto(Guid MaterialId, string Title, string? FileName, string Kind, DateTime CreatedAt, Guid ClassId, string ClassName, string? Link, long FileSize);
public sealed record MaterialFolderDto(Guid FolderId, Guid? ParentFolderId, string Name);
public sealed record MaterialLibraryDto(IReadOnlyList<MaterialFolderDto> Folders, MaterialPage Files);
public sealed record MaterialPage(IReadOnlyList<MaterialDto> Items, int TotalCount);
public sealed record MaterialDownload(Stream Content, string ContentType, string FileName);

public sealed record MaterialTitleInput(string Title);
public sealed record MaterialFilterInput(string? Kind, string? Search, int Page);
public sealed record MaterialLinkInput(string Title, string Url);
