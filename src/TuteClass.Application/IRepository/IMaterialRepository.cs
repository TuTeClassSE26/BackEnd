using TuteClass.Application.Services.Materials.Models;
using TuteClass.Domain.Entities.Materials;

namespace TuteClass.Application.IRepository;

public interface IMaterialRepository
{
    Task<LearningMaterial?> GetAsync(Guid id, CancellationToken ct);
    Task<(IReadOnlyList<LearningMaterial> Items, int Total)> ListAsync(Guid owner, string? kind, string? search, int page, CancellationToken ct, Guid? folderId = null, bool folderOnly = false);
    Task LockOwnerAsync(Guid owner, CancellationToken ct);
    Task<List<MaterialFolder>> FoldersAsync(Guid owner, CancellationToken ct);
    Task<List<LearningMaterial>> FolderFilesAsync(Guid owner, Guid folder, CancellationToken ct);
    void AddFolder(MaterialFolder folder);
    Task<IReadOnlyList<LearningMaterial>> ListSessionAsync(Guid sessionId, CancellationToken ct);
    Task<IReadOnlyList<StudentSharedMaterialDto>> ListSharedWithStudentAsync(Guid studentId, Guid? classId, CancellationToken ct);
    Task<bool> CanReadAsync(Guid materialId, Guid userId, CancellationToken ct);
    Task<bool> IsAttachedAsync(Guid materialId, CancellationToken ct);
    Task<SessionMaterial?> GetAttachmentAsync(Guid sessionId, Guid materialId, CancellationToken ct);
    void Add(LearningMaterial material);
    void Attach(SessionMaterial attachment);
    void Detach(SessionMaterial attachment);
}
