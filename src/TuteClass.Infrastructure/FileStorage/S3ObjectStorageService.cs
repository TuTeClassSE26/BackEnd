using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Infrastructure.FileStorage;

public sealed class S3ObjectStorageService(
    IAmazonS3 s3Client,
    ILogger<S3ObjectStorageService> logger) : IObjectStorageService
{
    public async Task UploadImmutableAsync(Stream content, string bucketName, string objectKey, string contentType,
        CancellationToken cancellationToken = default)
    {
        var request = new PutObjectRequest { BucketName = bucketName, Key = objectKey,
            InputStream = content, ContentType = contentType };
        request.Headers["If-None-Match"] = "*";
        try { await s3Client.PutObjectAsync(request, cancellationToken); }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            // Caller verifies stored size/checksum before reusing the immutable object.
        }
    }

    public async Task<string> UploadAsync(
        Stream content,
        string bucketName,
        string objectKey,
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

        try
        {
            var request = new PutObjectRequest
            {
                BucketName = bucketName,
                Key = objectKey,
                InputStream = content,
                ContentType = contentType
            };

            var response = await s3Client.PutObjectAsync(request, cancellationToken);

            logger.LogInformation(
                "Uploaded object to S3: Bucket={BucketName}, Key={Key}, ContentType={ContentType}, HttpStatusCode={StatusCode}",
                bucketName,
                objectKey,
                contentType,
                response.HttpStatusCode);

            return objectKey;
        }
        catch (AmazonS3Exception ex)
        {
            logger.LogError(
                ex,
                "AmazonS3Exception during PutObject: Bucket={BucketName}, Key={Key}, ErrorCode={ErrorCode}, StatusCode={StatusCode}",
                bucketName,
                objectKey,
                ex.ErrorCode,
                ex.StatusCode);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Unexpected error during S3 PutObject: Bucket={BucketName}, Key={Key}",
                bucketName,
                objectKey);
            throw;
        }
    }

    public async Task<Stream?> DownloadAsync(
        string bucketName,
        string objectKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucketName);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        try
        {
            var request = new GetObjectRequest
            {
                BucketName = bucketName,
                Key = objectKey
            };

            var response = await s3Client.GetObjectAsync(request, cancellationToken);
            return response.ResponseStream;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound || ex.ErrorCode == "NoSuchKey")
        {
            logger.LogWarning("S3 Object not found: Bucket={BucketName}, Key={Key}", bucketName, objectKey);
            return null;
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
            var request = new DeleteObjectRequest
            {
                BucketName = bucketName,
                Key = objectKey
            };

            await s3Client.DeleteObjectAsync(request, cancellationToken);
            logger.LogInformation("Deleted object from S3: Bucket={BucketName}, Key={Key}", bucketName, objectKey);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error deleting S3 object: Bucket={BucketName}, Key={Key}", bucketName, objectKey);
            throw;
        }
    }

    public async Task<bool> ExistsAsync(
        string bucketName,
        string objectKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucketName);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        try
        {
            var request = new GetObjectMetadataRequest
            {
                BucketName = bucketName,
                Key = objectKey
            };

            await s3Client.GetObjectMetadataAsync(request, cancellationToken);
            return true;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound || ex.ErrorCode == "NotFound" || ex.ErrorCode == "NoSuchKey")
        {
            return false;
        }
    }

    public Task<string> GetPresignedUrlAsync(
        string bucketName,
        string objectKey,
        TimeSpan expiry,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucketName);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);
        if (expiry <= TimeSpan.Zero || expiry > TimeSpan.FromHours(1))
        {
            throw new ArgumentOutOfRangeException(
                nameof(expiry),
                "Presigned URL expiry must be positive and no longer than one hour.");
        }

        try
        {
            var request = new GetPreSignedUrlRequest
            {
                BucketName = bucketName,
                Key = objectKey,
                Expires = DateTime.UtcNow.Add(expiry),
                Verb = HttpVerb.GET
            };

            var url = s3Client.GetPreSignedURL(request);
            return Task.FromResult(url);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to generate presigned URL: Bucket={BucketName}, Key={Key}", bucketName, objectKey);
            throw;
        }
    }
}
