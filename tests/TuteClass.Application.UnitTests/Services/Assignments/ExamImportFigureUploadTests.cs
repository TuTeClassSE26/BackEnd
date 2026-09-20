using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamImportFigureUploadTests
{
    private static readonly byte[] TinyPng =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52
    ];

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _teacherId = Guid.NewGuid();
    private readonly Mock<IExamImportJobRepository> _jobRepositoryMock = new();
    private readonly Mock<IObjectStorageService> _objectStorageServiceMock = new();
    private readonly Mock<IOutboxRepository> _outboxRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly AssignmentService _service;

    public ExamImportFigureUploadTests()
    {
        var currentUser = MockCurrentUser.CreateAuthenticated(_userId);
        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(repository => repository.GetTeacherProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = _teacherId, UserId = _userId });

        _outboxRepositoryMock
            .Setup(repository => repository.AddAsync(It.IsAny<OutboxMessage>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _unitOfWorkMock
            .Setup(work => work.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        _service = AssignmentServiceFactory.Create(
            currentUser.Object,
            userRepository.Object,
            Mock.Of<IAssignmentRepository>(),
            examImportJobRepository: _jobRepositoryMock.Object,
            objectStorageService: _objectStorageServiceMock.Object,
            outboxRepository: _outboxRepositoryMock.Object,
            unitOfWork: _unitOfWorkMock.Object,
            storageOptions: Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" }));
    }

    [Fact]
    public async Task UploadFigure_EmptyStream_Throws()
    {
        var jobId = Guid.NewGuid();
        SetupJob(jobId, ExamImportStatus.ReviewRequired);

        var act = () => _service.UploadExamImportFigureAsync(
            jobId,
            new ExamImportFigureUploadInput(new MemoryStream(), "a.png", "image/png", 0));

        var exception = await act.Should().ThrowAsync<BadRequestException>();
        exception.Which.Code.Should().Be("EMPTY_FIGURE_FILE");
    }

    [Fact]
    public async Task UploadFigure_WrongStatus_Throws()
    {
        var jobId = Guid.NewGuid();
        SetupJob(jobId, ExamImportStatus.Verified);

        var act = () => _service.UploadExamImportFigureAsync(
            jobId,
            new ExamImportFigureUploadInput(new MemoryStream(TinyPng), "a.png", "image/png", TinyPng.Length));

        var exception = await act.Should().ThrowAsync<BadRequestException>();
        exception.Which.Code.Should().Be("INVALID_JOB_STATUS");
    }

    [Fact]
    public async Task UploadFigure_StoresBasenameAndReturnsPresignedUrl()
    {
        var jobId = Guid.NewGuid();
        SetupJob(jobId, ExamImportStatus.ReviewRequired);
        string? uploadedKey = null;
        _objectStorageServiceMock
            .Setup(storage => storage.UploadAsync(
                It.IsAny<Stream>(),
                "result-bucket",
                It.IsAny<string>(),
                "image/png",
                It.IsAny<CancellationToken>()))
            .Callback<Stream, string, string, string, CancellationToken>((_, _, key, _, _) => uploadedKey = key)
            .ReturnsAsync((Stream _, string _, string key, string _, CancellationToken _) => key);
        _objectStorageServiceMock
            .Setup(storage => storage.GetPresignedUrlAsync(
                "result-bucket",
                It.IsAny<string>(),
                It.IsAny<TimeSpan>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string key, TimeSpan _, CancellationToken _) => $"https://signed/{key}");

        var result = await _service.UploadExamImportFigureAsync(
            jobId,
            new ExamImportFigureUploadInput(new MemoryStream(TinyPng), "circuit.PNG", "image/png", TinyPng.Length));

        result.Filename.Should().EndWith(".png");
        Path.GetFileName(result.Filename).Should().Be(result.Filename);
        uploadedKey.Should().Be($"imports/{jobId}/figures/{result.Filename}");
        result.ImageUrl.Should().Be($"https://signed/{uploadedKey}");
    }

    [Theory]
    [InlineData("notes.pdf", "application/pdf", "application/pdf")]
    [InlineData("notes.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    public async Task UploadFigure_PdfAndDocx_StoresAndReturnsPresignedUrl(string fileName, string contentType, string storedType)
    {
        var jobId = Guid.NewGuid();
        SetupJob(jobId, ExamImportStatus.ReviewRequired);
        string? uploadedType = null;
        _objectStorageServiceMock
            .Setup(storage => storage.UploadAsync(
                It.IsAny<Stream>(),
                "result-bucket",
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Callback<Stream, string, string, string, CancellationToken>((_, _, _, type, _) => uploadedType = type)
            .ReturnsAsync((Stream _, string _, string key, string _, CancellationToken _) => key);
        _objectStorageServiceMock
            .Setup(storage => storage.GetPresignedUrlAsync(
                "result-bucket",
                It.IsAny<string>(),
                It.IsAny<TimeSpan>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("https://signed/file");

        var bytes = new byte[] { 1, 2, 3, 4 };
        var result = await _service.UploadExamImportFigureAsync(
            jobId,
            new ExamImportFigureUploadInput(new MemoryStream(bytes), fileName, contentType, bytes.Length));

        Path.GetExtension(result.Filename).Should().Be(Path.GetExtension(fileName).ToLowerInvariant());
        uploadedType.Should().Be(storedType);
        result.ImageUrl.Should().Be("https://signed/file");
        if (fileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
        {
            _outboxRepositoryMock.Verify(
                repository => repository.AddAsync(
                    It.Is<OutboxMessage>(message => message.EventType == DocumentPreviewAiContract.EventType),
                    It.IsAny<CancellationToken>()),
                Times.Once);
            _unitOfWorkMock.Verify(work => work.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
        else
        {
            _outboxRepositoryMock.Verify(
                repository => repository.AddAsync(It.IsAny<OutboxMessage>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }
    }

    [Fact]
    public async Task UploadFigure_Gif_Throws()
    {
        var jobId = Guid.NewGuid();
        SetupJob(jobId, ExamImportStatus.ReviewRequired);

        var act = () => _service.UploadExamImportFigureAsync(
            jobId,
            new ExamImportFigureUploadInput(new MemoryStream(TinyPng), "a.gif", "image/gif", TinyPng.Length));

        var exception = await act.Should().ThrowAsync<BadRequestException>();
        exception.Which.Code.Should().Be("INVALID_FIGURE_TYPE");
    }

    private void SetupJob(Guid jobId, ExamImportStatus status)
    {
        _jobRepositoryMock
            .Setup(repository => repository.GetByIdAsync(jobId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExamImportJob
            {
                JobId = jobId,
                TeacherId = _teacherId,
                Status = status,
                ResultBucket = "result-bucket",
                ResultKey = "result.json"
            });
    }
}
