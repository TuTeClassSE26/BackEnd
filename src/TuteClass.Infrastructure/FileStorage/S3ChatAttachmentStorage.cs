using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Infrastructure.FileStorage;

public sealed class S3ChatAttachmentStorage(
    IAmazonS3 s3Client,
    ILogger<S3ChatAttachmentStorage> logger) : IChatAttachmentStorage
{
    public async Task PutAsync(
        string bucketName,
        string objectKey,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucketName);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);
        ArgumentNullException.ThrowIfNull(content);

        if (content.CanSeek && content.Position != 0)
        {
            content.Position = 0;
        }

        var request = new PutObjectRequest
        {
            BucketName = bucketName,
            Key = objectKey,
            InputStream = content,
            ContentType = contentType,
            AutoCloseStream = false
        };

        await s3Client.PutObjectAsync(request, cancellationToken);
        logger.LogInformation(
            "Chat attachment uploaded; Bucket={BucketName}, Key={Key}",
            bucketName,
            objectKey);
    }

    public async Task<ChatStorageReadResult?> OpenReadAsync(
        string bucketName,
        string objectKey,
        long? rangeStart,
        long? rangeEnd,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucketName);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        try
        {
            long totalLength;
            if (rangeStart.HasValue)
            {
                var metadata = await s3Client.GetObjectMetadataAsync(bucketName, objectKey, cancellationToken);
                totalLength = metadata.ContentLength;
                if (totalLength <= 0 || rangeStart.Value >= totalLength)
                {
                    throw new RangeNotSatisfiableException();
                }

                var end = rangeEnd.HasValue
                    ? Math.Min(rangeEnd.Value, totalLength - 1)
                    : totalLength - 1;
                if (end < rangeStart.Value)
                {
                    throw new RangeNotSatisfiableException();
                }

                var ranged = await s3Client.GetObjectAsync(new GetObjectRequest
                {
                    BucketName = bucketName,
                    Key = objectKey,
                    ByteRange = new ByteRange($"bytes={rangeStart.Value}-{end}")
                }, cancellationToken);

                return new ChatStorageReadResult(
                    new S3ObjectResponseStream(ranged),
                    totalLength,
                    rangeStart.Value,
                    end);
            }

            var response = await s3Client.GetObjectAsync(new GetObjectRequest
            {
                BucketName = bucketName,
                Key = objectKey
            }, cancellationToken);
            var length = response.ContentLength;
            return new ChatStorageReadResult(
                new S3ObjectResponseStream(response),
                length,
                0,
                Math.Max(0, length - 1));
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound || ex.ErrorCode == "NoSuchKey")
        {
            logger.LogWarning("Chat attachment missing; Bucket={BucketName}, Key={Key}", bucketName, objectKey);
            return null;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            throw new RangeNotSatisfiableException();
        }
    }

    public async Task DeleteAsync(
        string bucketName,
        string objectKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucketName);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        try
        {
            await s3Client.DeleteObjectAsync(new DeleteObjectRequest
            {
                BucketName = bucketName,
                Key = objectKey
            }, cancellationToken);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound || ex.ErrorCode == "NoSuchKey")
        {
            logger.LogInformation(
                "Chat attachment already absent; Bucket={BucketName}, Key={Key}",
                bucketName,
                objectKey);
        }
    }
}

internal sealed class S3ObjectResponseStream(GetObjectResponse response) : Stream
{
    private readonly Stream inner = response.ResponseStream;

    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => inner.CanSeek ? inner.Length : response.ContentLength;
    public override long Position
    {
        get => inner.CanSeek ? inner.Position : throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush() => inner.Flush();
    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => inner.ReadAsync(buffer, offset, count, cancellationToken);
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => inner.ReadAsync(buffer, cancellationToken);
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
            response.Dispose();
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await inner.DisposeAsync();
        response.Dispose();
        await base.DisposeAsync();
    }
}
