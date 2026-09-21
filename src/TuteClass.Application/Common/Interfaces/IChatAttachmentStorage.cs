namespace TuteClass.Application.Common.Interfaces;

public sealed record ChatStorageReadResult(
    Stream Stream,
    long TotalLength,
    long RangeStart,
    long RangeEnd);

public interface IChatAttachmentStorage
{
    Task PutAsync(
        string bucketName,
        string objectKey,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default);

    Task<ChatStorageReadResult?> OpenReadAsync(
        string bucketName,
        string objectKey,
        long? rangeStart,
        long? rangeEnd,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        string bucketName,
        string objectKey,
        CancellationToken cancellationToken = default);
}
