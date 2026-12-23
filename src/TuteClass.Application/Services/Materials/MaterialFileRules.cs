using System.IO.Compression;
using System.Text;
using TuteClass.Application.Common.Exceptions;

namespace TuteClass.Application.Services.Materials;

public static class MaterialFileRules
{
    public static long Limit(string kind) => kind switch
    {
        "media" => 100 * 1024 * 1024,
        "docs" => 25 * 1024 * 1024,
        _ => throw new BadRequestException("Nhóm tải lên không hợp lệ.")
    };

    public const string SupportedFormats = "Ảnh (JPG, PNG, WEBP), video (MP4, WEBM), PDF, Word, Excel, PowerPoint";

    /// <summary>The group a file belongs to, decided by its extension: "media" for images and videos, "docs" otherwise.</summary>
    public static string KindOf(string name)
    {
        var mime = MimeOf(name);
        return mime.StartsWith("image/") || mime.StartsWith("video/") ? "media" : "docs";
    }

    private static string MimeOf(string name) =>
        Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".webp" => "image/webp",
            ".mp4" => "video/mp4", ".webm" => "video/webm", ".pdf" => "application/pdf",
            ".doc" => "application/msword", ".xls" => "application/vnd.ms-excel", ".ppt" => "application/vnd.ms-powerpoint",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
            _ => throw new BadRequestException($"Định dạng file không được hỗ trợ. Chỉ nhận {SupportedFormats}.")
        };

    public static string Validate(string kind, string name, byte[] content)
    {
        if (content.Length == 0 || content.Length > Limit(kind))
            throw new BadRequestException("File rỗng hoặc vượt quá dung lượng cho phép.");
        var ext = Path.GetExtension(name).ToLowerInvariant();
        var mime = MimeOf(name);
        if ((kind == "media") != (mime.StartsWith("image/") || mime.StartsWith("video/")))
            throw new BadRequestException("File không đúng nhóm đã chọn. PDF, Word, Excel và PowerPoint thuộc Tài liệu.");
        bool Starts(params byte[] bytes) => content.AsSpan().StartsWith(bytes);
        bool Text(int offset, string value) => content.Length >= offset + value.Length &&
            Encoding.ASCII.GetString(content, offset, value.Length) == value;
        var valid = ext switch
        {
            ".jpg" or ".jpeg" => Starts(0xff, 0xd8, 0xff),
            ".png" => Starts(137, 80, 78, 71, 13, 10, 26, 10),
            ".webp" => Text(0, "RIFF") && Text(8, "WEBP"),
            ".mp4" => Text(4, "ftyp"),
            ".webm" => Starts(0x1a, 0x45, 0xdf, 0xa3),
            ".pdf" => Text(0, "%PDF-"),
            ".doc" or ".xls" or ".ppt" => Starts(0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1),
            _ => IsOfficeZip(content, ext)
        };
        if (!valid) throw new BadRequestException("Nội dung file không khớp định dạng hoặc file bị hỏng.");
        return mime;
    }

    private static bool IsOfficeZip(byte[] content, string ext)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
            var entry = ext switch { ".docx" => "word/document.xml", ".xlsx" => "xl/workbook.xml", _ => "ppt/presentation.xml" };
            return zip.GetEntry("[Content_Types].xml") != null && zip.GetEntry(entry) != null;
        }
        catch (InvalidDataException) { return false; }
    }
}
