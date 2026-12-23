using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Materials.Models;
using TuteClass.Domain.Entities.Materials;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class MaterialRepository(ApplicationDbContext db) : IMaterialRepository
{
    public Task<LearningMaterial?> GetAsync(Guid id, CancellationToken ct)
        => db.LearningMaterials.SingleOrDefaultAsync(x => x.MaterialId == id, ct);
    public async Task<(IReadOnlyList<LearningMaterial> Items, int Total)> ListAsync(Guid owner, string? kind, string? search, int page, CancellationToken ct, Guid? folderId = null, bool folderOnly = false)
    {
        var query = db.LearningMaterials.AsNoTracking().Where(x => x.UploadedByUserId == owner);
        if (folderOnly) query = query.Where(x => x.FolderId == folderId);
        if (!string.IsNullOrEmpty(kind)) query = query.Where(x => x.MaterialType == kind);
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(x => x.Title.ToLower().Contains(search.ToLower()));
        var total = await query.CountAsync(ct);
        return (await query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.MaterialId).Skip((page - 1) * 20).Take(20).ToListAsync(ct), total);
    }
    public async Task<IReadOnlyList<LearningMaterial>> ListSessionAsync(Guid sessionId, CancellationToken ct)
        => await db.Set<SessionMaterial>().Where(x => x.SessionId == sessionId)
            .Select(x => x.Material).Where(x => !x.IsDeleted).OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
    public async Task<IReadOnlyList<StudentSharedMaterialDto>> ListSharedWithStudentAsync(Guid studentId, Guid? classId, CancellationToken ct)
    {
        var query = db.Set<SessionMaterial>().AsNoTracking().Where(x =>
            !x.Material.IsDeleted && !x.Session.IsDeleted && !x.Session.Class.IsDeleted &&
            x.Session.Class.ClassStudents.Any(student => !student.IsDeleted && student.Status == "Active" && student.StudentId == studentId));
        if (classId is Guid selected) query = query.Where(x => x.Session.ClassId == selected);
        var rows = await query.Select(x => new StudentSharedMaterialDto(
            x.MaterialId,
            x.Material.Title,
            x.Material.FileName,
            x.Material.MaterialType,
            x.Material.CreatedAt,
            x.Session.ClassId,
            x.Session.Class.ClassName,
            x.Material.MaterialType == "links" ? x.Material.FileUrl : null,
            x.Material.FileSize)).ToListAsync(ct);
        return rows
            .GroupBy(item => (item.MaterialId, item.ClassId))
            .Select(group => group.First())
            .OrderByDescending(item => item.CreatedAt)
            .ToList();
    }
    public Task<bool> CanReadAsync(Guid materialId, Guid userId, CancellationToken ct)
        => db.Set<SessionMaterial>().AnyAsync(x => x.MaterialId == materialId && !x.Material.IsDeleted && !x.Session.IsDeleted &&
            !x.Session.Class.IsDeleted && (x.Session.Class.Teacher.UserId == userId ||
            x.Session.Class.ClassStudents.Any(s => !s.IsDeleted && s.Status == "Active" && s.Student.UserId == userId)), ct);
    public Task<bool> IsAttachedAsync(Guid materialId, CancellationToken ct)
        => db.Set<SessionMaterial>().AnyAsync(x => x.MaterialId == materialId && !x.Session.IsDeleted, ct);
    public Task<SessionMaterial?> GetAttachmentAsync(Guid sessionId, Guid materialId, CancellationToken ct)
        => db.Set<SessionMaterial>().SingleOrDefaultAsync(x => x.SessionId == sessionId && x.MaterialId == materialId, ct);
    public void Add(LearningMaterial material) => db.Add(material);
    public async Task LockOwnerAsync(Guid owner, CancellationToken ct)
    {
        if (!db.Database.IsRelational()) return;
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Library lock requires a transaction.");
        await db.Users.FromSqlInterpolated($"SELECT * FROM \"Users\" WHERE \"UserId\" = {owner} FOR UPDATE").AsNoTracking().ToListAsync(ct);
    }
    public Task<List<MaterialFolder>> FoldersAsync(Guid owner, CancellationToken ct)
        => db.Set<MaterialFolder>().Where(x => x.OwnerId == owner).OrderBy(x => x.Name).ToListAsync(ct);
    public Task<List<LearningMaterial>> FolderFilesAsync(Guid owner, Guid folder, CancellationToken ct)
        => db.LearningMaterials.Where(x => x.UploadedByUserId == owner && x.FolderId == folder).ToListAsync(ct);
    public void AddFolder(MaterialFolder folder) => db.Add(folder);
    public void Attach(SessionMaterial attachment) => db.Add(attachment);
    public void Detach(SessionMaterial attachment) => db.Remove(attachment);
}
