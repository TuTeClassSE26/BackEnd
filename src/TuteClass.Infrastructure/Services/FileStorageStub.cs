using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Infrastructure.Services;

/// <summary>
/// Placeholder until Cloudinary (or other storage) is configured.
/// </summary>
public sealed class FileStorageStub : IFileStorage
{
    public Task<string> UploadAsync(
        Stream content,
        string fileName,
        string contentType,
        string subFolder = "avatars",
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult($"stub://uploads/{subFolder}/{fileName}");
    }

    public Task DeleteAsync(string fileUrl, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
