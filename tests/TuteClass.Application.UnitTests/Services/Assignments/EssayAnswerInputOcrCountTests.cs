using FluentAssertions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class EssayAnswerInputOcrCountTests
{
    private static StudentAnswer Answer(string? text, params (string ContentType, bool Deleted)[] files)
    {
        var answer = new StudentAnswer { AnswerText = text };
        foreach (var (contentType, deleted) in files)
            answer.Attachments.Add(new StudentAnswerAttachment { ContentType = contentType, IsDeleted = deleted });
        return answer;
    }

    [Fact]
    public void NoAnswer_NeedsNoOcr() => EssayAnswerInput.OcrImageCount(null).Should().Be(0);

    [Fact]
    public void TypedText_NeedsNoOcr() => EssayAnswerInput.OcrImageCount(Answer("x = 2")).Should().Be(0);

    [Theory]
    [InlineData("https://cdn.example/a.png")]
    [InlineData("http://cdn.example/a.png")]
    [InlineData("data:image/png;base64,AAAA")]
    public void InlineImageReference_CountsAsOneImage(string text)
        => EssayAnswerInput.OcrImageCount(Answer(text)).Should().Be(1);

    [Fact]
    public void OnlyLiveImageAttachments_Count()
        => EssayAnswerInput.OcrImageCount(Answer("x", ("image/jpeg", false), ("image/png", false),
            ("image/png", true), ("application/pdf", false))).Should().Be(2);
}
