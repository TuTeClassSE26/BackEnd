using System.Text;
using FluentAssertions;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Materials;

namespace TuteClass.Application.UnitTests.Services.Materials;

public sealed class MaterialFileRulesTests
{
    private static readonly byte[] Png = [137, 80, 78, 71, 13, 10, 26, 10, 0, 0];

    [Theory]
    [InlineData("anh.png", "media")]
    [InlineData("ANH.JPG", "media")]
    [InlineData("bai-giang.mp4", "media")]
    [InlineData("de-cuong.pdf", "docs")]
    [InlineData("giao-an.docx", "docs")]
    [InlineData("bang-diem.xlsx", "docs")]
    [InlineData("slide.ppt", "docs")]
    public void KindOf_PicksTheGroupFromTheExtension(string name, string expected) =>
        MaterialFileRules.KindOf(name).Should().Be(expected);

    [Theory]
    [InlineData("ghi-chu.txt")]
    [InlineData("tai-lieu.zip")]
    [InlineData("khong-co-duoi")]
    public void KindOf_RejectsUnsupportedFiles(string name) =>
        FluentActions.Invoking(() => MaterialFileRules.KindOf(name))
            .Should().Throw<BadRequestException>().WithMessage("Định dạng file không được hỗ trợ*");

    [Fact]
    public void Validate_AcceptsFilesInTheirInferredGroup()
    {
        MaterialFileRules.Validate(MaterialFileRules.KindOf("anh.png"), "anh.png", Png).Should().Be("image/png");
        MaterialFileRules.Validate(MaterialFileRules.KindOf("de.pdf"), "de.pdf", Encoding.ASCII.GetBytes("%PDF-1.7")).Should().Be("application/pdf");
    }
}
