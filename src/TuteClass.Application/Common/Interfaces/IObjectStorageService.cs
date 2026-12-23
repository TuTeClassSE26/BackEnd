namespace TuteClass.Application.Common.Interfaces;

public interface IObjectStorageService
{
    // Implementations must create-if-absent; existing objects must never be overwritten.
    Task UploadImmutableAsync(Stream content, string bucketName, string objectKey, string contentType,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Storage does not support immutable conditional writes.");

    Task<string> UploadAsync(
        Stream content,
        string bucketName,
        string objectKey,
        string contentType,
        CancellationToken cancellationToken = default);

    Task<Stream?> DownloadAsync(
        string bucketName,
        string objectKey,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        string bucketName,
        string objectKey,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(
        string bucketName,
        string objectKey,
        CancellationToken cancellationToken = default);

    Task<string> GetPresignedUrlAsync(
        string bucketName,
        string objectKey,
        TimeSpan expiry,
        CancellationToken cancellationToken = default);
}
