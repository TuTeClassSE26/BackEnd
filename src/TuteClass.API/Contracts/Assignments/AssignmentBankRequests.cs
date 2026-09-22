using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace TuteClass.API.Contracts.Assignments;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateAssignmentFolderRequest([Required, StringLength(255)] string Name, Guid? ParentFolderId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RenameAssignmentFolderRequest([Required, StringLength(255)] string Name, Guid ExpectedVersion);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MoveAssignmentFolderRequest([property: JsonRequired] Guid? ParentFolderId, Guid ExpectedVersion);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MoveBankAssignmentRequest([property: JsonRequired] Guid? FolderId, Guid ExpectedVersion);
