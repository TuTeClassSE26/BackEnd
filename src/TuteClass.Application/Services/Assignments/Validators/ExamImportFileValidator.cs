using System.IO.Compression;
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
                "Định dạng tệp không được hỗ trợ. Chỉ chấp nhận tệp .pdf hoặc .docx.",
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
        else
        {
            throw new BadRequestException(
                "Định dạng tệp không được hỗ trợ. Chỉ chấp nhận tệp .pdf hoặc .docx.",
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

    private static string? NormalizeContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType)) return null;
        return contentType.Split(';', 2)[0].Trim();
    }
}
