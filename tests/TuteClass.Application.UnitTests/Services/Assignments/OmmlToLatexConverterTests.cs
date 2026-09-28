using System.IO.Compression;
using System.Xml.Linq;
using FluentAssertions;
using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class OmmlToLatexConverterTests
{
    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string M = OmmlToLatexConverter.MathNamespace;

    [Fact]
    public void TryConvert_Fraction_ReturnsLatexFrac()
    {
        var math = ParseMath(
            "<m:f><m:num><m:r><m:t>a</m:t></m:r></m:num>" +
            "<m:den><m:r><m:t>b</m:t></m:r></m:den></m:f>");

        OmmlToLatexConverter.TryConvert(math).Should().Be(@"\frac{a}{b}");
    }

    [Fact]
    public void TryConvert_Subscript_ReturnsGroupedIndex()
    {
        var math = ParseMath(
            "<m:sSub><m:e><m:r><m:t>u</m:t></m:r></m:e>" +
            "<m:sub><m:r><m:t>20</m:t></m:r></m:sub></m:sSub>");

        OmmlToLatexConverter.TryConvert(math).Should().Be("{u}_{20}");
    }

    [Fact]
    public void TryConvert_Radical_ReturnsSqrt()
    {
        var math = ParseMath("<m:rad><m:e><m:r><m:t>2</m:t></m:r></m:e></m:rad>");

        OmmlToLatexConverter.TryConvert(math).Should().Be(@"\sqrt{2}");
    }

    [Fact]
    public void TryConvert_IncompleteFraction_ReturnsNull()
    {
        var math = ParseMath("<m:f><m:num><m:r><m:t>a</m:t></m:r></m:num></m:f>");

        OmmlToLatexConverter.TryConvert(math).Should().BeNull();
    }

    [Fact]
    public void Read_MixedTextAndMath_KeepsOrderWithoutStub()
    {
        using var stream = DocxZip(Document(
            "<w:p>" +
            "<w:r><w:t>Tính </w:t></w:r>" +
            MathXml("<m:sSub><m:e><m:r><m:t>u</m:t></m:r></m:e><m:sub><m:r><m:t>20</m:t></m:r></m:sub></m:sSub>") +
            "</w:p>"));

        var preview = DocxStructuredPreviewReader.Read(stream, "bai.docx");

        preview.Blocks.Should().ContainSingle();
        var inlines = preview.Blocks[0].Inlines.Should().NotBeNull().And.Subject.ToList();
        inlines.Should().HaveCount(2);
        inlines[0].Type.Should().Be("text");
        inlines[0].Text.Should().Be("Tính ");
        inlines[1].Type.Should().Be("equation");
        inlines[1].Latex.Should().Be("{u}_{20}");
        inlines.Should().NotContain(item => item.Latex == OmmlToLatexConverter.FallbackLatex);
        preview.Stats.Equations.Should().Be(1);
        preview.Stats.Paragraphs.Should().Be(1);
    }

    [Fact]
    public void Read_ArithmeticSequenceFormula_ConvertsDisplayMath()
    {
        var body =
            MathParagraph(
                "<m:sSub><m:e><m:r><m:t>u</m:t></m:r></m:e><m:sub><m:r><m:t>n</m:t></m:r></m:sub></m:sSub>" +
                "<m:r><m:t>=</m:t></m:r>" +
                "<m:sSub><m:e><m:r><m:t>u</m:t></m:r></m:e><m:sub><m:r><m:t>1</m:t></m:r></m:sub></m:sSub>" +
                "<m:r><m:t>+</m:t></m:r>" +
                "<m:d><m:e><m:r><m:t>n-1</m:t></m:r></m:e></m:d>" +
                "<m:r><m:t>d</m:t></m:r>") +
            MathParagraph(
                "<m:f><m:num><m:r><m:t>13</m:t></m:r></m:num>" +
                "<m:den><m:r><m:t>28</m:t></m:r></m:den></m:f>");
        using var stream = DocxZip(Document(body));

        var preview = DocxStructuredPreviewReader.Read(stream, "toan11.docx");

        preview.Blocks.Should().HaveCount(2);
        preview.Blocks.Should().OnlyContain(block => block.Type == "equation");
        preview.Blocks[0].Latex.Should().Be(@"{u}_{n}={u}_{1}+\left(n-1\right)d");
        preview.Blocks[1].Latex.Should().Be(@"\frac{13}{28}");
        preview.Stats.Equations.Should().Be(2);
        preview.Stats.Paragraphs.Should().Be(0);
        preview.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void Read_TableCellMath_FillsInlines()
    {
        using var stream = DocxZip(Document(
            "<w:tbl><w:tr><w:tc><w:p>" +
            "<w:r><w:t>P=</w:t></w:r>" +
            MathXml(
                "<m:f><m:num><m:r><m:t>13</m:t></m:r></m:num>" +
                "<m:den><m:r><m:t>28</m:t></m:r></m:den></m:f>") +
            "</w:p></w:tc></w:tr></w:tbl>"));

        var preview = DocxStructuredPreviewReader.Read(stream, "table.docx");

        var cell = preview.Blocks.Should().ContainSingle().Subject.Rows.Should().ContainSingle().Subject.Cells.Should().ContainSingle().Subject;
        cell.Inlines.Should().NotBeNull();
        cell.Inlines![0].Text.Should().Be("P=");
        cell.Inlines[1].Latex.Should().Be(@"\frac{13}{28}");
    }

    private static XElement ParseMath(string inner)
        => XElement.Parse($"<m:oMath xmlns:m=\"{M}\">{inner}</m:oMath>");

    private static string MathXml(string inner)
        => $"<m:oMath xmlns:m=\"{M}\">{inner}</m:oMath>";

    private static string MathParagraph(string inner)
        => $"<w:p><m:oMathPara xmlns:m=\"{M}\"><m:oMath>{inner}</m:oMath></m:oMathPara></w:p>";

    private static string Document(string bodyInner)
        => $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document xmlns:w=\"{W}\" xmlns:m=\"{M}\"><w:body>{bodyInner}</w:body></w:document>";

    private static MemoryStream DocxZip(string documentXml)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("word/document.xml");
            using var writer = new StreamWriter(entry.Open());
            writer.Write(documentXml);
        }

        stream.Position = 0;
        return stream;
    }
}
