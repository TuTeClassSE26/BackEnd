using TuteClass.Application.Services.ClassTerms.Models;
using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Application.IRepository;

public interface IClassTermRepository
{
    /// <summary>Kỳ của giáo viên kèm số lớp, mới nhất (StartDate giảm dần) trước.</summary>
    Task<IReadOnlyList<ClassTermDto>> GetByTeacherAsync(Guid teacherId, CancellationToken cancellationToken = default);

    Task<ClassTerm?> GetOwnedAsync(Guid termId, Guid teacherId, CancellationToken cancellationToken = default);

    Task<bool> ExistsByNormalizedNameAsync(Guid teacherId, string normalizedName, Guid? excludeTermId, CancellationToken cancellationToken = default);

    Task AddAsync(ClassTerm term, CancellationToken cancellationToken = default);

    /// <summary>Đưa mọi lớp của kỳ về "chưa xếp kỳ" (dùng khi xóa kỳ) và trả số lớp bị ảnh hưởng.</summary>
    Task<int> UnassignClassesAsync(Guid termId, CancellationToken cancellationToken = default);

    Task<ClassEntity?> GetOwnedClassAsync(Guid classId, Guid teacherId, CancellationToken cancellationToken = default);
}
