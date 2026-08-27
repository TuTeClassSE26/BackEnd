using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Services.ExamImports;
using TuteClass.Infrastructure.FileStorage;

namespace TuteClass.Application.UnitTests.Infrastructure.Services;

public sealed class S3ObjectStorageServiceTests
{
    private readonly Mock<IAmazonS3> _s3ClientMock = new();
    private readonly Mock<ILogger<S3ObjectStorageService>> _loggerMock = new();

    private readonly S3ObjectStorageService _storageService;

    public S3ObjectStorageServiceTests()
    {
        _storageService = new S3ObjectStorageService(
            _s3ClientMock.Object,
            _loggerMock.Object);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3601)]
    public async Task GetPresignedUrlAsync_UnsafeExpiry_IsRejected(int expirySeconds)
    {
        var act = () => _storageService.GetPresignedUrlAsync(
            "test-bucket",
            "imports/job/preview.pdf",
            TimeSpan.FromSeconds(expirySeconds));

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task UploadAsync_ValidParameters_CallsPutObjectAsyncAndReturnsKey()
    {
        // Arrange
        PutObjectRequest? capturedRequest = null;
        _s3ClientMock
            .Setup(x => x.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
            .Callback<PutObjectRequest, CancellationToken>((req, _) => capturedRequest = req)
            .ReturnsAsync(new PutObjectResponse { HttpStatusCode = HttpStatusCode.OK });

        using var stream = new MemoryStream("%PDF-1.4"u8.ToArray());

        // Act
        var resultKey = await _storageService.UploadAsync(
            stream,
            "test-bucket",
            "imports/123/original/source.pdf",
            "application/pdf");

        // Assert
        resultKey.Should().Be("imports/123/original/source.pdf");
        capturedRequest.Should().NotBeNull();
        capturedRequest!.BucketName.Should().Be("test-bucket");
        capturedRequest.Key.Should().Be("imports/123/original/source.pdf");
        capturedRequest.ContentType.Should().Be("application/pdf");
        capturedRequest.InputStream.Should().BeSameAs(stream);
    }

    [Fact]
    public async Task UploadAsync_WhenStreamNotAtPositionZero_ResetsPositionBeforeUploading()
    {
        // Arrange
        using var stream = new MemoryStream("%PDF-1.4"u8.ToArray());
        stream.Position = 5; // offset

        _s3ClientMock
            .Setup(x => x.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PutObjectResponse { HttpStatusCode = HttpStatusCode.OK });

        // Act
        await _storageService.UploadAsync(
            stream,
            "test-bucket",
            "imports/123/original/source.pdf",
            "application/pdf");

        // Assert
        stream.Position.Should().Be(0);
    }

    [Fact]
    public async Task UploadAsync_WhenS3ThrowsAmazonS3Exception_LogsAndRethrows()
    {
        // Arrange
        _s3ClientMock
            .Setup(x => x.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AmazonS3Exception("Bucket does not exist")
            {
                ErrorCode = "NoSuchBucket",
                StatusCode = HttpStatusCode.NotFound
            });

        using var stream = new MemoryStream("%PDF-1.4"u8.ToArray());

        // Act
        var act = () => _storageService.UploadAsync(
            stream,
            "non-existent-bucket",
            "imports/123/original/source.pdf",
            "application/pdf");

        // Assert
        await act.Should().ThrowAsync<AmazonS3Exception>()
            .WithMessage("*Bucket does not exist*");
    }

    [Fact]
    public async Task DownloadAsync_ObjectExists_ReturnsStream()
    {
        // Arrange
        var contentStream = new MemoryStream("file-content"u8.ToArray());
        _s3ClientMock
            .Setup(x => x.GetObjectAsync(It.IsAny<GetObjectRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GetObjectResponse
            {
                ResponseStream = contentStream,
                HttpStatusCode = HttpStatusCode.OK
            });

        // Act
        var result = await _storageService.DownloadAsync("test-bucket", "key/path");

        // Assert
        result.Should().NotBeNull();
        result.Should().BeSameAs(contentStream);
    }

    [Fact]
    public async Task DownloadAsync_ObjectNotFound_ReturnsNull()
    {
        // Arrange
        _s3ClientMock
            .Setup(x => x.GetObjectAsync(It.IsAny<GetObjectRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AmazonS3Exception("Not Found")
            {
                ErrorCode = "NoSuchKey",
                StatusCode = HttpStatusCode.NotFound
            });

        // Act
        var result = await _storageService.DownloadAsync("test-bucket", "non-existent-key");

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task DeleteAsync_ValidReference_DeletesExactObject()
    {
        DeleteObjectRequest? capturedRequest = null;
        _s3ClientMock
            .Setup(x => x.DeleteObjectAsync(It.IsAny<DeleteObjectRequest>(), It.IsAny<CancellationToken>()))
            .Callback<DeleteObjectRequest, CancellationToken>((request, _) => capturedRequest = request)
            .ReturnsAsync(new DeleteObjectResponse { HttpStatusCode = HttpStatusCode.NoContent });

        await _storageService.DeleteAsync(
            "exam-bucket",
            "imports/job-id/original/source.pdf",
            CancellationToken.None);

        capturedRequest.Should().NotBeNull();
        capturedRequest!.BucketName.Should().Be("exam-bucket");
        capturedRequest.Key.Should().Be("imports/job-id/original/source.pdf");
    }

    [Fact]
    public async Task DeleteAsync_WhenS3Fails_RethrowsForCallerToHandleCompensationFailure()
    {
        _s3ClientMock
            .Setup(x => x.DeleteObjectAsync(It.IsAny<DeleteObjectRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AmazonS3Exception("delete unavailable"));

        var act = () => _storageService.DeleteAsync("exam-bucket", "imports/job/source.pdf");

        await act.Should().ThrowAsync<AmazonS3Exception>()
            .WithMessage("delete unavailable");
    }

    [Fact]
    public async Task ExistsAsync_ObjectExists_ReturnsTrue()
    {
        // Arrange
        _s3ClientMock
            .Setup(x => x.GetObjectMetadataAsync(It.IsAny<GetObjectMetadataRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GetObjectMetadataResponse { HttpStatusCode = HttpStatusCode.OK });

        // Act
        var exists = await _storageService.ExistsAsync("test-bucket", "existing-key");

        // Assert
        exists.Should().BeTrue();
    }

    [Fact]
    public async Task ExistsAsync_ObjectNotFound_ReturnsFalse()
    {
        // Arrange
        _s3ClientMock
            .Setup(x => x.GetObjectMetadataAsync(It.IsAny<GetObjectMetadataRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AmazonS3Exception("Not Found")
            {
                ErrorCode = "NotFound",
                StatusCode = HttpStatusCode.NotFound
            });

        // Act
        var exists = await _storageService.ExistsAsync("test-bucket", "missing-key");

        // Assert
        exists.Should().BeFalse();
    }
}
