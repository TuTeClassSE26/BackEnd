using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using TuteClass.API.Contracts.ExamImports;
using TuteClass.API.Controllers;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.UnitTests.API.Controllers;

public sealed class ExamImportControllerFigureTests
{
    private readonly Mock<IAssignmentService> _assignmentServiceMock = new();
    private readonly ExamImportController _controller;

    public ExamImportControllerFigureTests()
    {
        _controller = new ExamImportController(_assignmentServiceMock.Object);
    }

    [Fact]
    public async Task UploadFigure_EmptyFile_ThrowsBadRequest()
    {
        var act = () => _controller.UploadFigure(
            Guid.NewGuid(),
            new ExamImportFigureUploadRequest(null),
            CancellationToken.None);

        var exception = await act.Should().ThrowAsync<BadRequestException>();
        exception.Which.Code.Should().Be("EMPTY_FIGURE_FILE");
    }

    [Fact]
    public async Task UploadFigure_ValidFile_ReturnsOk()
    {
        var jobId = Guid.NewGuid();
        var file = new FormFileStub("circuit.png", "image/png", [1, 2, 3]);
        _assignmentServiceMock
            .Setup(service => service.UploadExamImportFigureAsync(
                jobId,
                It.IsAny<ExamImportFigureUploadInput>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExamImportFigureUploadResultDto("abc.png", "https://signed/abc.png"));

        var result = await _controller.UploadFigure(
            jobId,
            new ExamImportFigureUploadRequest(file),
            CancellationToken.None);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = ok.Value.Should().BeOfType<ExamImportFigureUploadResponse>().Subject;
        response.Filename.Should().Be("abc.png");
        response.ImageUrl.Should().Be("https://signed/abc.png");
    }

    private sealed class FormFileStub : Microsoft.AspNetCore.Http.IFormFile
    {
        private readonly byte[] _bytes;

        public FormFileStub(string fileName, string contentType, byte[] bytes)
        {
            FileName = fileName;
            ContentType = contentType;
            _bytes = bytes;
            Length = bytes.Length;
        }

        public string ContentType { get; }
        public string ContentDisposition => $"form-data; name=\"file\"; filename=\"{FileName}\"";
        public Microsoft.AspNetCore.Http.IHeaderDictionary Headers { get; } = new Microsoft.AspNetCore.Http.HeaderDictionary();
        public long Length { get; }
        public string Name => "file";
        public string FileName { get; }
        public void CopyTo(Stream target) => target.Write(_bytes);
        public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default)
        {
            target.Write(_bytes);
            return Task.CompletedTask;
        }
        public Stream OpenReadStream() => new MemoryStream(_bytes);
    }
}
