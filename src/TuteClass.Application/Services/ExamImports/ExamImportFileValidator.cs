using System.IO.Compression;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;

namespace TuteClass.Application.Services.ExamImports;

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
        if (!string.IsNullOrWhiteSpace(contentType) && !AllowedPdfMimeTypes.Contains(contentType.Trim()))
        {
            throw new BadRequestException(
                "Loại MIME của tệp PDF không hợp lệ.",
                "UNSUPPORTED_EXAM_FILE_TYPE");
        }
    }

    private static void ValidateDocxMime(string contentType)
    {
        if (!string.IsNullOrWhiteSpace(contentType) && !AllowedDocxMimeTypes.Contains(contentType.Trim()))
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

    private static void ValidateDocxContent(Stream stream)
    {
        var originalPosition = stream.CanSeek ? stream.Position : 0;
        try
        {
            if (stream.CanSeek)
            {
                stream.Position = 0;
            }

            bool hasContentTypes = false;
            bool hasDocumentXml = false;

            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
            {
                foreach (var entry in archive.Entries)
                {
                    var normalizedPath = entry.FullName.Replace('\\', '/').TrimStart('/');
                    if (string.Equals(normalizedPath, "[Content_Types].xml", StringComparison.OrdinalIgnoreCase))
                    {
                        hasContentTypes = true;
                    }
                    else if (string.Equals(normalizedPath, "word/document.xml", StringComparison.OrdinalIgnoreCase))
                    {
                        hasDocumentXml = true;
                    }

                    if (hasContentTypes && hasDocumentXml)
                    {
                        break;
                    }
                }
            }

            if (!hasContentTypes || !hasDocumentXml)
            {
                throw new BadRequestException(
                    "Tệp DOCX không hợp lệ hoặc thiếu cấu trúc [Content_Types].xml và word/document.xml.",
                    "INVALID_EXAM_FILE");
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
}
