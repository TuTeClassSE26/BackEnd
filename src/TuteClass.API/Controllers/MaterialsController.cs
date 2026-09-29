using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Materials;

namespace TuteClass.API.Controllers;

[Authorize]
[ApiController]
[Route("api/materials")]
public sealed class MaterialsController(IMaterialService service) : ControllerBase
{
    [HttpGet("library")]
    public Task<MaterialLibraryDto> Library([FromQuery] Guid? folderId, [FromQuery] string? kind, [FromQuery] string? search, [FromQuery] int page = 1, CancellationToken ct = default)
        => service.LibraryAsync(folderId, kind, search, page, ct);
    public sealed record FolderRequest(string Name, Guid? ParentFolderId);
    public sealed record MoveRequest(Guid? FolderId);
    [HttpPost("folders")]
    public Task<MaterialFolderDto> CreateFolder(FolderRequest request, CancellationToken ct) => service.CreateFolderAsync(request.Name, request.ParentFolderId, ct);
    [HttpPut("folders/{id:guid}")]
    public async Task<IActionResult> UpdateFolder(Guid id, FolderRequest request, CancellationToken ct) { await service.UpdateFolderAsync(id, request.Name, request.ParentFolderId, ct); return NoContent(); }
    [HttpDelete("folders/{id:guid}")]
    public async Task<IActionResult> DeleteFolder(Guid id, CancellationToken ct) { await service.DeleteFolderAsync(id, ct); return NoContent(); }
    [HttpPatch("{id:guid}/folder")]
    public async Task<IActionResult> Move(Guid id, MoveRequest request, CancellationToken ct) { await service.MoveFileAsync(id, request.FolderId, ct); return NoContent(); }
    [HttpGet]
    public Task<MaterialPage> List([FromQuery] string? kind, [FromQuery] string? search, [FromQuery] int page = 1, CancellationToken ct = default)
        => service.ListAsync(kind, search, page, ct);
    [HttpGet("sessions/{sessionId:guid}")]
    public Task<IReadOnlyList<MaterialDto>> Session(Guid sessionId, CancellationToken ct) => service.ListSessionAsync(sessionId, ct);
    [HttpPost("upload")]
    [RequestSizeLimit(106 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 106 * 1024 * 1024)]
    public async Task<MaterialDto> Upload([FromForm] IFormFile file, [FromForm] string kind, [FromForm] Guid? sessionId, [FromForm] Guid? folderId, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return await service.UploadAsync(kind, file.FileName, stream, sessionId, ct, folderId);
    }
    public sealed record LinkRequest(string Title, string Url, Guid? SessionId, Guid? FolderId = null);
    [HttpPost("links")]
    public Task<MaterialDto> Link(LinkRequest request, CancellationToken ct) => service.AddLinkAsync(request.Title, request.Url, request.SessionId, ct, request.FolderId);
    [HttpPut("sessions/{sessionId:guid}/{materialId:guid}")]
    public async Task<IActionResult> Attach(Guid sessionId, Guid materialId, CancellationToken ct) { await service.AttachAsync(sessionId, materialId, ct); return NoContent(); }
    [HttpDelete("sessions/{sessionId:guid}/{materialId:guid}")]
    public async Task<IActionResult> Detach(Guid sessionId, Guid materialId, CancellationToken ct) { await service.DetachAsync(sessionId, materialId, ct); return NoContent(); }
    [HttpGet("{id:guid}/download")]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        var result = await service.DownloadAsync(id, ct);
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(result.Content, result.ContentType, result.FileName);
    }
    public sealed record RenameRequest(string Title);
    [HttpPatch("{id:guid}")]
    public async Task<IActionResult> Rename(Guid id, RenameRequest request, CancellationToken ct) { await service.RenameAsync(id, request.Title, ct); return NoContent(); }
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) { await service.DeleteAsync(id, ct); return NoContent(); }
}
