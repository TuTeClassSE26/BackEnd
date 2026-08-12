using TuteClass.Application.Services.Classes.Models;

namespace TuteClass.Application.Services.Classes;

/// <summary>
/// Classes use cases. Add methods here — do not create another service for this module.
/// </summary>
public interface IClassService
{
    Task<StudentClassOverviewDto> GetStudentClassOverviewAsync(
        GetStudentClassOverviewInput input,
        CancellationToken cancellationToken = default);
}
