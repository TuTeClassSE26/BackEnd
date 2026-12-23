using System.IO.Compression;
using System.Linq;
using System.Xml;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Validators;

public sealed class ExamImportFileValidator(IOptions<ExamImportOptions> options) : IExamImportFileValidator
{
    private static readonly byte[] PdfMagicBytes = "%PDF-"u8.ToArray();

    private static readonly HashSet<string> AllowedPdfMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf",
        "application/x-pdf",
        "application/acrobat",
        "applications/vnd.pdf",
        "text/pdf",
        "application/octet-stream"
    };

    private static readonly HashSet<string> AllowedDocxMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "application/msword",
        "application/x-zip-compressed",
        "application/zip",
        "application/octet-stream"
    };

    private static readonly HashSet<string> AllowedPptxMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        "application/x-zip-compressed",
        "application/zip",
        "application/octet-stream"
    };

    private static readonly HashSet<string> AllowedOdtMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/vnd.oasis.opendocument.text",
        "application/x-vnd.oasis.opendocument.text",
        "application/zip",
        "application/octet-stream"
    };

    private static readonly HashSet<string> AllowedDocMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/msword",
        "application/octet-stream"
    };

    private static readonly HashSet<string> AllowedWpdMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/vnd.wordperfect",
        "application/wordperfect",
        "application/x-wordperfect",
        "application/octet-stream"
    };

    private static readonly byte[] OleCompoundMagicBytes = [0xD0, 0xCF, 0x11, 0xE0];

    public void Validate(Stream stream, string fileName, string contentType, long length)
    {
        if (stream is null || length <= 0)
        {
            throw new BadRequestException("Tệp đề thi không được để trống.", "EMPTY_EXAM_FILE");
        }

        if (!stream.CanSeek)
        {
            throw new BadRequestException(
                "Luồng dữ liệu tệp không hỗ trợ kiểm tra an toàn.",
                "UNSUPPORTED_EXAM_FILE_STREAM");
        }

        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new BadRequestException("Tên tệp không hợp lệ.", "EMPTY_EXAM_FILE");
        }

        var maxSizeBytes = (long)options.Value.MaxFileSizeMb * 1024 * 1024;
        if (length > maxSizeBytes)
        {
            throw new BadRequestException(
                $"Kích thước tệp ({length} bytes) vượt quá giới hạn cho phép ({options.Value.MaxFileSizeMb} MB).",
                "EXAM_FILE_TOO_LARGE");
        }

        var extension = Path.GetExtension(fileName);
        if (string.IsNullOrEmpty(extension))
        {
            throw new BadRequestException(
                "Định dạng tệp không được hỗ trợ. Chỉ chấp nhận tệp .pdf, .docx, .pptx, .doc, .wpd hoặc .odt.",
                "UNSUPPORTED_EXAM_FILE_TYPE");
        }

        if (string.Equals(extension, ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            ValidatePdfMime(contentType);
            ValidatePdfContent(stream);
        }
        else if (string.Equals(extension, ".docx", StringComparison.OrdinalIgnoreCase))
        {
            ValidateDocxMime(contentType);
            ValidateDocxContent(stream);
        }
        else if (string.Equals(extension, ".pptx", StringComparison.OrdinalIgnoreCase))
        {
            ValidatePptxMime(contentType);
            ValidateOoxmlContent(
                stream,
                requiredEntries: ["[Content_Types].xml", "ppt/presentation.xml"],
                invalidMessage: "Tệp PPTX không hợp lệ hoặc thiếu cấu trúc [Content_Types].xml và ppt/presentation.xml.");
        }
        else if (string.Equals(extension, ".odt", StringComparison.OrdinalIgnoreCase))
        {
            ValidateOdtMime(contentType);
            ValidateOoxmlContent(
                stream,
                requiredEntries: ["mimetype"],
                invalidMessage: "Tệp ODT không phải là định dạng OpenDocument ZIP hợp lệ.");
        }
        else if (string.Equals(extension, ".doc", StringComparison.OrdinalIgnoreCase))
        {
            ValidateDocMime(contentType);
            ValidateOleCompoundContent(stream, "Tệp DOC không hợp lệ hoặc bị hỏng (thiếu chữ ký OLE).");
        }
        else if (string.Equals(extension, ".wpd", StringComparison.OrdinalIgnoreCase))
        {
            ValidateWpdMime(contentType);
            ValidateNonEmptyContent(stream, "Tệp WPD không được để trống.");
        }
        else
        {
            throw new BadRequestException(
                "Định dạng tệp không được hỗ trợ. Chỉ chấp nhận tệp .pdf, .docx, .pptx, .doc, .wpd hoặc .odt.",
                "UNSUPPORTED_EXAM_FILE_TYPE");
        }
    }

    private static void ValidatePdfMime(string contentType)
    {
        var normalized = NormalizeContentType(contentType);
        if (normalized is null || !AllowedPdfMimeTypes.Contains(normalized))
        {
            throw new BadRequestException(
                "Loại MIME của tệp PDF không hợp lệ.",
                "UNSUPPORTED_EXAM_FILE_TYPE");
        }
    }

    private static void ValidateDocxMime(string contentType)
    {
        var normalized = NormalizeContentType(contentType);
        if (normalized is null || !AllowedDocxMimeTypes.Contains(normalized))
        {
            throw new BadRequestException(
                "Loại MIME của tệp DOCX không hợp lệ.",
                "UNSUPPORTED_EXAM_FILE_TYPE");
        }
    }

    private static void ValidatePptxMime(string contentType)
        => ValidateMime(contentType, AllowedPptxMimeTypes, "Loại MIME của tệp PPTX không hợp lệ.");

    private static void ValidateOdtMime(string contentType)
        => ValidateMime(contentType, AllowedOdtMimeTypes, "Loại MIME của tệp ODT không hợp lệ.");

    private static void ValidateDocMime(string contentType)
        => ValidateMime(contentType, AllowedDocMimeTypes, "Loại MIME của tệp DOC không hợp lệ.");

    private static void ValidateWpdMime(string contentType)
        => ValidateMime(contentType, AllowedWpdMimeTypes, "Loại MIME của tệp WPD không hợp lệ.");

    private static void ValidateMime(string contentType, HashSet<string> allowed, string message)
    {
        var normalized = NormalizeContentType(contentType);
        if (normalized is null || !allowed.Contains(normalized))
        {
            throw new BadRequestException(message, "UNSUPPORTED_EXAM_FILE_TYPE");
        }
    }

    private static void ValidatePdfContent(Stream stream)
    {
        var originalPosition = stream.CanSeek ? stream.Position : 0;
        try
        {
            if (stream.CanSeek)
            {
                stream.Position = 0;
            }

            var buffer = new byte[PdfMagicBytes.Length];
            var bytesRead = stream.Read(buffer, 0, buffer.Length);

            if (bytesRead < PdfMagicBytes.Length || !buffer.SequenceEqual(PdfMagicBytes))
            {
                throw new BadRequestException(
                    "Tệp PDF không hợp lệ hoặc bị hỏng (thiếu chữ ký %PDF-).",
                    "INVALID_EXAM_FILE");
            }
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }
        }
    }

    private void ValidateDocxContent(Stream stream)
    {
        var originalPosition = stream.CanSeek ? stream.Position : 0;
        try
        {
            if (stream.CanSeek)
            {
                stream.Position = 0;
            }

            ZipArchiveEntry? contentTypesEntry = null;
            ZipArchiveEntry? documentXmlEntry = null;

            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
            {
                if (archive.Entries.Count > options.Value.MaxDocxEntryCount)
                {
                    throw new BadRequestException(
                        "Tệp DOCX có quá nhiều thành phần nén.",
                        "INVALID_EXAM_FILE");
                }

                long totalUncompressedBytes = 0;
                var maxUncompressedBytes = (long)options.Value.MaxDocxUncompressedSizeMb * 1024 * 1024;
                foreach (var entry in archive.Entries)
                {
                    totalUncompressedBytes = checked(totalUncompressedBytes + entry.Length);
                    if (totalUncompressedBytes > maxUncompressedBytes)
                    {
                        throw new BadRequestException(
                            "Kích thước giải nén của tệp DOCX vượt giới hạn an toàn.",
                            "INVALID_EXAM_FILE");
                    }

                    var normalizedPath = entry.FullName.Replace('\\', '/').TrimStart('/');
                    if (string.Equals(normalizedPath, "[Content_Types].xml", StringComparison.OrdinalIgnoreCase))
                    {
                        contentTypesEntry = entry;
                    }
                    else if (string.Equals(normalizedPath, "word/document.xml", StringComparison.OrdinalIgnoreCase))
                    {
                        documentXmlEntry = entry;
                    }
                }

                if (contentTypesEntry is null || documentXmlEntry is null)
                {
                    throw new BadRequestException(
                        "Tệp DOCX không hợp lệ hoặc thiếu cấu trúc [Content_Types].xml và word/document.xml.",
                        "INVALID_EXAM_FILE");
                }

                ValidateXmlEntry(contentTypesEntry);
                ValidateXmlEntry(documentXmlEntry);
            }
        }
        catch (BadRequestException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new BadRequestException(
                "Tệp DOCX không phải là định dạng nén OOXML ZIP hợp lệ.",
                "INVALID_EXAM_FILE");
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }
        }
    }

    private void ValidateXmlEntry(ZipArchiveEntry entry)
    {
        if (entry.Length <= 0 || entry.Length > options.Value.MaxDocxXmlPartSizeBytes)
        {
            throw new BadRequestException(
                "Thành phần XML bắt buộc trong tệp DOCX không hợp lệ.",
                "INVALID_EXAM_FILE");
        }

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = options.Value.MaxDocxXmlPartSizeBytes,
            IgnoreComments = true,
            IgnoreWhitespace = true
        };

        using var entryStream = entry.Open();
        using var reader = XmlReader.Create(entryStream, settings);
        while (reader.Read())
        {
        }
    }

    private void ValidateOoxmlContent(Stream stream, string[] requiredEntries, string invalidMessage)
    {
        var originalPosition = stream.CanSeek ? stream.Position : 0;
        try
        {
            if (stream.CanSeek)
            {
                stream.Position = 0;
            }

            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            if (archive.Entries.Count > options.Value.MaxDocxEntryCount)
            {
                throw new BadRequestException(
                    "Tệp có quá nhiều thành phần nén.",
                    "INVALID_EXAM_FILE");
            }

            var names = archive.Entries
                .Select(entry => entry.FullName.Replace('\\', '/').TrimStart('/'))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (requiredEntries.Any(required => !names.Contains(required)))
            {
                throw new BadRequestException(invalidMessage, "INVALID_EXAM_FILE");
            }
        }
        catch (BadRequestException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new BadRequestException(invalidMessage, "INVALID_EXAM_FILE");
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }
        }
    }

    private static void ValidateOleCompoundContent(Stream stream, string invalidMessage)
    {
        ValidateMagicBytes(stream, OleCompoundMagicBytes, invalidMessage);
    }

    private static void ValidateNonEmptyContent(Stream stream, string emptyMessage)
    {
        var originalPosition = stream.CanSeek ? stream.Position : 0;
        try
        {
            if (stream.CanSeek)
            {
                stream.Position = 0;
            }

            var buffer = new byte[1];
            if (stream.Read(buffer, 0, 1) < 1)
            {
                throw new BadRequestException(emptyMessage, "INVALID_EXAM_FILE");
            }
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }
        }
    }

    private static void ValidateMagicBytes(Stream stream, byte[] magic, string invalidMessage)
    {
        var originalPosition = stream.CanSeek ? stream.Position : 0;
        try
        {
            if (stream.CanSeek)
            {
                stream.Position = 0;
            }

            var buffer = new byte[magic.Length];
            var bytesRead = stream.Read(buffer, 0, buffer.Length);
            if (bytesRead < magic.Length || !buffer.SequenceEqual(magic))
            {
                throw new BadRequestException(invalidMessage, "INVALID_EXAM_FILE");
            }
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }
        }
    }

    private static string? NormalizeContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType)) return null;
        return contentType.Split(';', 2)[0].Trim();
    }
}
