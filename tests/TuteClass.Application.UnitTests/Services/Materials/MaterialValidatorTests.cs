using TuteClass.Application.Services.Materials.Models;
using TuteClass.Application.Services.Materials.Validators;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.Materials;

public sealed class MaterialValidatorTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("   ", false)]
    [InlineData("Bài\0học", false)]
    [InlineData("  Bài học.pdf  ", true)]
    public void TitleHandlesMissingAndNormalizedInput(string? title, bool valid)
        => Assert.Equal(valid, new MaterialTitleValidator().Validate(new MaterialTitleInput(title!)).IsValid);

    [Theory]
    [InlineData("docs", 1, true)]
    [InlineData(null, 100000, true)]
    [InlineData("other", 1, false)]
    [InlineData("docs", 0, false)]
    [InlineData("docs", 100001, false)]
    public void FilterChecksKindAndPage(string? kind, int page, bool valid)
        => Assert.Equal(valid, new MaterialFilterValidator().Validate(new MaterialFilterInput(kind, null, page)).IsValid);

    [Theory]
    [InlineData(null, false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("https://user:password@example.com/file", false)]
    [InlineData(" https://example.com/file ", true)]
    public void LinkChecksSchemeAndCredentials(string? url, bool valid)
        => Assert.Equal(valid, new MaterialLinkValidator(new MaterialTitleValidator())
            .Validate(new MaterialLinkInput("Tài liệu", url!)).IsValid);
}
