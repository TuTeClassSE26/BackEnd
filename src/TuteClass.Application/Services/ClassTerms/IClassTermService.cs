using TuteClass.Application.Services.ClassTerms.Models;

namespace TuteClass.Application.Services.ClassTerms;

public interface IClassTermService
{
    Task<IReadOnlyList<ClassTermDto>> GetMyTermsAsync(CancellationToken cancellationToken = default);

    Task<ClassTermDto> CreateAsync(SaveClassTermInput input, CancellationToken cancellationToken = default);

    Task<ClassTermDto> UpdateAsync(Guid termId, SaveClassTermInput input, CancellationToken cancellationToken = default);

    /// <summary>Xóa kỳ; các lớp trong kỳ không bị xóa mà chuyển về "chưa xếp kỳ".</summary>
    Task<DeleteClassTermResultDto> DeleteAsync(Guid termId, CancellationToken cancellationToken = default);

    /// <summary>Gán lớp vào kỳ (termId = null: bỏ khỏi kỳ).</summary>
    Task AssignClassAsync(Guid classId, Guid? termId, CancellationToken cancellationToken = default);
}
