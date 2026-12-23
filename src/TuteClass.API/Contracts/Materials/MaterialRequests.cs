namespace TuteClass.API.Contracts.Materials;

public sealed record FolderRequest(string Name, Guid? ParentFolderId);
public sealed record MoveRequest(Guid? FolderId);
public sealed record LinkRequest(string Title, string Url, Guid? SessionId, Guid? FolderId = null);
public sealed record RenameRequest(string Title);
