using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Helpers;

internal static class DocxStructuredPreviewReader
{
    public static DocxStructuredPreviewDto Read(Stream docxStream, string fileName)
    {
        var started = DateTime.UtcNow;
        using var archive = new System.IO.Compression.ZipArchive(docxStream, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true);
        var documentEntry = archive.GetEntry("word/document.xml")
            ?? throw new InvalidOperationException("DOCX thiếu word/document.xml.");

        using var documentStream = documentEntry.Open();
        var document = XDocument.Load(documentStream);
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";

        var relationships = ReadRelationships(archive);
        var mediaByTarget = ReadMedia(archive);
        var blocks = new List<DocxPreviewBlockDto>();
        var warnings = new List<string>();
        var paragraphs = 0;
        var tables = 0;
        var tableDataRows = 0;
        var images = 0;
        var equations = 0;

        foreach (var element in document.Root?.Descendants() ?? [])
        {
            if (element.Name == w + "tbl")
            {
                tables++;
                var rows = new List<DocxPreviewTableRowDto>();
                foreach (var row in element.Elements(w + "tr"))
                {
                    var cells = row.Elements(w + "tc")
                        .Select(cell => MapCell(cell, w, a, relationships, mediaByTarget, ref images, warnings))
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

            if (element.Name == w + "p" && element.Parent?.Name != w + "tc")
            {
                var inlines = ReadInlines(element, w, ref equations);
                var image = FindImage(element, w, a, relationships, mediaByTarget, warnings);
                if (image is not null)
                {
                    images++;
                    blocks.Add(new DocxPreviewBlockDto("image", Image: image));
                }

                if (inlines.Count > 0)
                {
                    paragraphs++;
                    blocks.Add(new DocxPreviewBlockDto("paragraph", Inlines: inlines));
                }
            }
        }

        using var sha = SHA256.Create();
        docxStream.Position = 0;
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

    private static IReadOnlyList<DocxPreviewInlineDto> ReadInlines(XElement paragraph, XNamespace w, ref int equations)
    {
        var inlines = new List<DocxPreviewInlineDto>();
        foreach (var run in paragraph.Elements(w + "r"))
        {
            var text = string.Concat(run.Elements(w + "t").Select(item => item.Value));
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            var bold = run.Element(w + "rPr")?.Element(w + "b") is not null;
            var italic = run.Element(w + "rPr")?.Element(w + "i") is not null;
            inlines.Add(new DocxPreviewInlineDto("text", Text: text, Bold: bold, Italic: italic));
        }

        if (paragraph.Descendants().Any(item => item.Name.LocalName.Contains("oMath", StringComparison.OrdinalIgnoreCase)))
        {
            equations++;
            inlines.Add(new DocxPreviewInlineDto("equation", Latex: "\\text{công thức}"));
        }

        return inlines;
    }

    private static DocxPreviewTableCellDto MapCell(
        XElement cell,
        XNamespace w,
        XNamespace a,
        IReadOnlyDictionary<string, string> relationships,
        IReadOnlyDictionary<string, (string ContentType, string DataUrl, string Sha256)> media,
        ref int images,
        List<string> warnings)
    {
        var text = string.Concat(cell.Descendants(w + "t").Select(item => item.Value));
        var image = FindImage(cell, w, a, relationships, media, warnings);
        if (image is not null)
        {
            images++;
        }

        return new DocxPreviewTableCellDto(text, Image: image);
    }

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
