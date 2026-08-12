namespace TuteClass.Application.Common.Interfaces;

public interface IFileStorage
{
    Task<string> UploadAsync(
        Stream content,
        string fileName,
        string contentType,
        string subFolder = "avatars",
        CancellationToken cancellationToken = default);

    Task DeleteAsync(string fileUrl, CancellationToken cancellationToken = default);
}
