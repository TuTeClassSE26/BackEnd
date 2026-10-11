using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class EssayAnswerInputTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("(Học sinh chưa nhập bài làm)")]
    public async Task EmptyAnswerWithoutImagesCannotBeGraded(string text)
    {
        await Assert.ThrowsAsync<BadRequestException>(() => EssayAnswerInput.ResolveAsync(
            new StudentAnswer { AnswerText = text }, Mock.Of<IEssayGradingAiClient>(MockBehavior.Strict),
            Mock.Of<IObjectStorageService>(MockBehavior.Strict), "bucket"));
    }

    [Theory]
    [InlineData("(Học sinh chưa nhập bài làm)", "Image solution")]
    [InlineData("", "Image solution")]
    [InlineData("Typed solution", "Typed solution\n\nImage solution")]
    [InlineData("Image solution", "Image solution")]
    public async Task ImageIsReadWithOrWithoutText(string text, string expected)
    {
        var ai = new Mock<IEssayGradingAiClient>();
        ai.Setup(x => x.OcrStudentAnswerAsync(It.IsAny<StudentOcrAiRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StudentOcrAiResponse("success", "Image solution", null, 1m, []));
        var storage = new Mock<IObjectStorageService>();
        storage.Setup(x => x.GetPresignedUrlAsync("bucket", "image", It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("https://stored/image");
        var answer = new StudentAnswer { AnswerText = text };
        answer.Attachments.Add(new() { ObjectKey = "image", ContentType = "image/png" });
        Assert.Equal(expected, await EssayAnswerInput.ResolveAsync(answer, ai.Object, storage.Object, "bucket"));
        Assert.Equal(text, answer.AnswerText);
        ai.Verify(x => x.OcrStudentAnswerAsync(It.IsAny<StudentOcrAiRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TextOnlyDoesNotNeedOcr()
    {
        var ai = new Mock<IEssayGradingAiClient>(MockBehavior.Strict);
        Assert.Equal("Typed solution", await EssayAnswerInput.ResolveAsync(new() { AnswerText = "Typed solution" },
            ai.Object, Mock.Of<IObjectStorageService>(), "bucket"));
    }

    [Fact]
    public async Task EmptyOcrStopsEvenWithTypedText()
    {
        var ai = new Mock<IEssayGradingAiClient>();
        ai.Setup(x => x.OcrStudentAnswerAsync(It.IsAny<StudentOcrAiRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StudentOcrAiResponse("success", "", null, 0m, []));
        var answer = new StudentAnswer { AnswerText = "Typed solution" };
        answer.Attachments.Add(new() { ObjectKey = "image", ContentType = "image/png" });
        var storage = new Mock<IObjectStorageService>();
        storage.Setup(x => x.GetPresignedUrlAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("https://stored/image");
        await Assert.ThrowsAsync<ServiceUnavailableException>(() => EssayAnswerInput.ResolveAsync(answer, ai.Object, storage.Object, "bucket"));
    }
}
