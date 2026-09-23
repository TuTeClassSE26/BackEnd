using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Parser preview chấm bài: DOCX là file ZIP. Hàm này mở zip, đọc word/document.xml,
/// rồi tách thành block JSON (đoạn / bảng / ảnh / công thức) để frontend render.
/// Không dùng Word, LibreOffice hay Mammoth — chỉ ZipArchive + XDocument.
/// </summary>
internal static class DocxStructuredPreviewReader
{
    /// <summary>
    /// Điểm vào: nhận stream file .docx, trả DTO structured preview.
    /// </summary>
    public static DocxStructuredPreviewDto Read(Stream docxStream, string fileName)
    {
        var started = DateTime.UtcNow;
        // DOCX = ZIP; leaveOpen để còn hash toàn bộ file ở cuối.
        using var archive = new System.IO.Compression.ZipArchive(docxStream, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true);
        var documentEntry = archive.GetEntry("word/document.xml")
            ?? throw new InvalidOperationException("DOCX thiếu word/document.xml.");

        using var documentStream = documentEntry.Open();
        var document = XDocument.Load(documentStream);
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main"; // chữ, đoạn, bảng
        XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main"; // ảnh DrawingML

        var relationships = ReadRelationships(archive); // rId → đường dẫn word/media/...
        var mediaByTarget = ReadMedia(archive); // bytes ảnh → data URL
        var blocks = new List<DocxPreviewBlockDto>();
        var warnings = new List<string>();
        var paragraphs = 0;
        var tables = 0;
        var tableDataRows = 0;
        var images = 0;
        var equations = 0;

        // Descendants() đi hết cây XML: gặp bảng thì map hàng/cột; gặp đoạn ngoài ô thì đọc chữ + OMML.
        foreach (var element in document.Root?.Descendants() ?? [])
        {
            if (element.Name == w + "tbl")
            {
                tables++;
                var rows = new List<DocxPreviewTableRowDto>();
                foreach (var row in element.Elements(w + "tr"))
                {
                    var cells = row.Elements(w + "tc")
                        .Select(cell => MapCell(cell, w, a, relationships, mediaByTarget, ref images, ref equations, warnings))
                        .ToList();
                    rows.Add(new DocxPreviewTableRowDto(cells));
                    if (rows.Count > 1)
                    {
                        tableDataRows++;
                    }
                }

                blocks.Add(new DocxPreviewBlockDto("table", Rows: rows));
                continue;
            }

            // Bỏ đoạn nằm trong ô bảng — MapCell đã đọc rồi, tránh nhân đôi.
            if (element.Name == w + "p" && element.Parent?.Name != w + "tc")
            {
                var inlines = ReadInlines(element, w, ref equations, warnings);
                var image = FindImage(element, w, a, relationships, mediaByTarget, warnings);
                if (image is not null)
                {
                    images++;
                    blocks.Add(new DocxPreviewBlockDto("image", Image: image));
                }

                AppendParagraphBlocks(blocks, inlines, ref paragraphs);
            }
        }

        using var sha = SHA256.Create();
        docxStream.Position = 0;
        // Hash cả file để FE/cache biết preview này thuộc đúng bản nộp nào.
        var hash = Convert.ToHexString(sha.ComputeHash(docxStream)).ToLowerInvariant();

        return new DocxStructuredPreviewDto(
            FileName: fileName,
            Blocks: blocks,
            Stats: new DocxPreviewStatsDto(
                Paragraphs: paragraphs,
                Tables: tables,
                TableDataRows: tableDataRows,
                Images: images,
                Equations: equations,
                ProcessingMilliseconds: (int)Math.Max(1, (DateTime.UtcNow - started).TotalMilliseconds),
                SourceSha256: hash),
            Warnings: warnings);
    }

    /// <summary>
    /// Đọc word/_rels/document.xml.rels: map Id (rId1, …) sang Target (media/image1.png).
    /// Ảnh trong document.xml chỉ lưu rId, cần file này mới tìm được file thật trong zip.
    /// </summary>
    private static Dictionary<string, string> ReadRelationships(System.IO.Compression.ZipArchive archive)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var rels = archive.GetEntry("word/_rels/document.xml.rels");
        if (rels is null)
        {
            return map;
        }

        using var stream = rels.Open();
        var document = XDocument.Load(stream);
        XNamespace relNs = "http://schemas.openxmlformats.org/package/2006/relationships";
        foreach (var relationship in document.Root?.Elements(relNs + "Relationship") ?? [])
        {
            var id = relationship.Attribute("Id")?.Value;
            var target = relationship.Attribute("Target")?.Value;
            if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(target))
            {
                map[id] = target.Replace('\\', '/');
            }
        }

        return map;
    }

    /// <summary>
    /// Đọc mọi file trong word/media/, encode base64 thành data URL để FE hiện ảnh không cần S3 lần nữa.
    /// </summary>
    private static Dictionary<string, (string ContentType, string DataUrl, string Sha256)> ReadMedia(
        System.IO.Compression.ZipArchive archive)
    {
        var media = new Dictionary<string, (string, string, string)>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries.Where(item => item.FullName.StartsWith("word/media/", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = entry.Open();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            var bytes = memory.ToArray();
            var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            var contentType = entry.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                ? "image/png"
                : entry.Name.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)
                    ? "image/gif"
                    : "image/jpeg";
            media[entry.FullName.Replace('\\', '/')] = (contentType, $"data:{contentType};base64,{Convert.ToBase64String(bytes)}", sha);
        }

        return media;
    }

    /// <summary>
    /// Đưa nội dung đoạn vào danh sách block:
    /// - Chỉ có công thức (không chữ) → block type "equation" để FE KaTeX căn giữa như Word.
    /// - Có chữ (kèm hoặc không kèm công thức) → block type "paragraph" với inlines xen kẽ.
    /// </summary>
    private static void AppendParagraphBlocks(
        List<DocxPreviewBlockDto> blocks,
        IReadOnlyList<DocxPreviewInlineDto> inlines,
        ref int paragraphs)
    {
        if (inlines.Count == 0)
        {
            return;
        }

        if (inlines.All(inline => inline.Type == "equation"))
        {
            foreach (var equation in inlines)
            {
                blocks.Add(new DocxPreviewBlockDto("equation", Latex: equation.Latex));
            }

            return;
        }

        paragraphs++;
        blocks.Add(new DocxPreviewBlockDto("paragraph", Inlines: inlines));
    }

    /// <summary>
    /// Đi từng con trực tiếp của w:p theo đúng thứ tự Word:
    /// w:r = chữ; m:oMath / m:oMathPara = công thức → OmmlToLatexConverter ra LaTeX.
    /// Convert fail thì vẫn giữ chỗ bằng \text{công thức} và ghi warning.
    /// </summary>
    private static IReadOnlyList<DocxPreviewInlineDto> ReadInlines(
        XElement paragraph,
        XNamespace w,
        ref int equations,
        List<string> warnings)
    {
        var inlines = new List<DocxPreviewInlineDto>();
        foreach (var child in paragraph.Elements())
        {
            if (child.Name == w + "r")
            {
                AppendRun(inlines, child, w);
                continue;
            }

            if (!OmmlToLatexConverter.IsMathElement(child))
            {
                continue;
            }

            equations++;
            var latex = OmmlToLatexConverter.TryConvert(child);
            if (latex is null)
            {
                warnings.Add("Không chuyển được công thức.");
                latex = OmmlToLatexConverter.FallbackLatex;
            }

            inlines.Add(new DocxPreviewInlineDto("equation", Latex: latex));
        }

        return inlines;
    }

    /// <summary>
    /// Gom w:t trong một run thành inline type "text", kèm đậm/nghiêng từ w:rPr.
    /// </summary>
    private static void AppendRun(List<DocxPreviewInlineDto> inlines, XElement run, XNamespace w)
    {
        var text = string.Concat(run.Elements(w + "t").Select(item => item.Value));
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var bold = run.Element(w + "rPr")?.Element(w + "b") is not null;
        var italic = run.Element(w + "rPr")?.Element(w + "i") is not null;
        inlines.Add(new DocxPreviewInlineDto("text", Text: text, Bold: bold, Italic: italic));
    }

    /// <summary>
    /// Một ô bảng: đọc từng đoạn bên trong (chữ + công thức) và ảnh nếu có.
    /// Text là bản phẳng (chỉ w:t); Inlines giữ công thức để FE render KaTeX trong ô.
    /// </summary>
    private static DocxPreviewTableCellDto MapCell(
        XElement cell,
        XNamespace w,
        XNamespace a,
        IReadOnlyDictionary<string, string> relationships,
        IReadOnlyDictionary<string, (string ContentType, string DataUrl, string Sha256)> media,
        ref int images,
        ref int equations,
        List<string> warnings)
    {
        var inlines = new List<DocxPreviewInlineDto>();
        foreach (var paragraph in cell.Elements(w + "p"))
        {
            inlines.AddRange(ReadInlines(paragraph, w, ref equations, warnings));
        }

        var text = string.Concat(cell.Descendants(w + "t").Select(item => item.Value));
        var image = FindImage(cell, w, a, relationships, media, warnings);
        if (image is not null)
        {
            images++;
        }

        return new DocxPreviewTableCellDto(
            text,
            Inlines: inlines.Count > 0 ? inlines : null,
            Image: image);
    }

    /// <summary>
    /// Tìm r:embed trong phạm vi XML, đổi rId → file media, trả DTO ảnh (data URL).
    /// Không có embed hoặc thiếu file trong zip thì trả null.
    /// </summary>
    private static DocxPreviewImageDto? FindImage(
        XElement scope,
        XNamespace w,
        XNamespace a,
        IReadOnlyDictionary<string, string> relationships,
        IReadOnlyDictionary<string, (string ContentType, string DataUrl, string Sha256)> media,
        List<string> warnings)
    {
        XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var embed = scope.Descendants().Attributes(r + "embed").FirstOrDefault()?.Value;
        if (string.IsNullOrWhiteSpace(embed) || !relationships.TryGetValue(embed, out var target))
        {
            return null;
        }

        var path = target.StartsWith("word/", StringComparison.OrdinalIgnoreCase) ? target : $"word/{target.TrimStart('/')}";
        if (!media.TryGetValue(path, out var file))
        {
            warnings.Add($"Không đọc được ảnh {target}.");
            return null;
        }

        var alt = scope.Descendants(a + "blip").FirstOrDefault()?.Parent?.Parent
            ?.Descendants().FirstOrDefault(item => item.Name.LocalName == "docPr")
            ?.Attribute("descr")?.Value;
        return new DocxPreviewImageDto(file.ContentType, file.DataUrl, file.Sha256, alt);
    }
}
