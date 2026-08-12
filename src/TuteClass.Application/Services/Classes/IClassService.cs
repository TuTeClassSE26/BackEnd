using TuteClass.Application.Services.Classes.Models;

namespace TuteClass.Application.Services.Classes;

/// <summary>
/// Service interface for Classes use cases.
/// </summary>
public interface IClassService
{
    Task<CreateClassOptionsDto> GetCreateClassOptionsAsync(
        CancellationToken cancellationToken = default);

    Task<CreateClassResultDto> CreateClassAsync(
        CreateClassInput input,
        CancellationToken cancellationToken = default);

    Task<UploadClassImageResultDto> UploadClassImageAsync(
        UploadClassImageInput input,
        CancellationToken cancellationToken = default);
}
