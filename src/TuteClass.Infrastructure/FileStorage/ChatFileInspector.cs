using System.Buffers.Binary;
using System.Text;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Communication;
using TuteClass.Application.Services.Communication.Validators;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.FileStorage;

public sealed class ChatFileInspector : IChatFileInspector
{
    private static readonly byte[] PdfMagic = "%PDF"u8.ToArray();
    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegMagic = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] RiffMagic = "RIFF"u8.ToArray();
    private static readonly byte[] WebpMagic = "WEBP"u8.ToArray();
    private static readonly byte[] ZipMagic = "PK"u8.ToArray();
    private static readonly byte[] RarMagic = "Rar!"u8.ToArray();
    private static readonly byte[] SevenZipMagic = [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C];
    private static readonly byte[] GzMagic = [0x1F, 0x8B];
    private static readonly byte[] ExeMagic = "MZ"u8.ToArray();
    private static readonly byte[] WebmMagic = [0x1A, 0x45, 0xDF, 0xA3];
    private static readonly byte[] OggMagic = "OggS"u8.ToArray();
    private static readonly byte[] FtypMagic = "ftyp"u8.ToArray();

    public ChatInspectedFile Inspect(
        string fileName,
        string declaredContentType,
        ReadOnlySpan<byte> content,
        long sizeBytes)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > ChatAttachmentRules.MaxFileNameLength)
        {
            throw new UnsupportedMediaTypeException("File name is missing or too long.");
        }

        if (content.IsEmpty || sizeBytes <= 0)
        {
            throw new UnsupportedMediaTypeException("Empty files are not allowed.");
        }

        if (StartsWith(content, SevenZipMagic) || StartsWith(content, GzMagic) || StartsWith(content, ExeMagic))
        {
            throw new UnsupportedMediaTypeException("This file type is not allowed.");
        }

        var extension = Path.GetExtension(fileName).Trim().ToLowerInvariant();
        if (extension is ".7z" or ".tar" or ".gz" or ".tgz" or ".exe" or ".html" or ".htm" or ".svg"
            or ".docm" or ".xlsm" or ".pptm" or ".dotm" or ".xltm" or ".potm" or ".js")
        {
            throw new UnsupportedMediaTypeException("This file type is not allowed.");
        }

        var inspected = extension switch
        {
            ".jpg" or ".jpeg" or ".jfif" => InspectImage(fileName, content, sizeBytes, ChatMediaKind.Image, "image/jpeg", JpegMagic, TryReadJpegSize),
            ".png" => InspectImage(fileName, content, sizeBytes, ChatMediaKind.Image, "image/png", PngMagic, TryReadPngSize),
            ".webp" => InspectWebp(fileName, content, sizeBytes),
            ".pdf" => InspectFixed(fileName, content, sizeBytes, ChatMediaKind.Document, "application/pdf", ".pdf", PdfMagic, ChatAttachmentRules.MaxDocumentBytes),
            ".txt" => InspectText(fileName, content, sizeBytes),
            ".docx" => InspectZipDocument(fileName, content, sizeBytes, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", ".docx"),
            ".xlsx" => InspectZipDocument(fileName, content, sizeBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ".xlsx"),
            ".pptx" => InspectZipDocument(fileName, content, sizeBytes, "application/vnd.openxmlformats-officedocument.presentationml.presentation", ".pptx"),
            ".zip" => InspectFixed(fileName, content, sizeBytes, ChatMediaKind.Archive, "application/zip", ".zip", ZipMagic, ChatAttachmentRules.MaxArchiveBytes),
            ".rar" => InspectFixed(fileName, content, sizeBytes, ChatMediaKind.Archive, "application/vnd.rar", ".rar", RarMagic, ChatAttachmentRules.MaxArchiveBytes),
            ".webm" => InspectAudio(fileName, content, sizeBytes, "audio/webm", ".webm", WebmMagic),
            ".ogg" or ".oga" => InspectAudio(fileName, content, sizeBytes, "audio/ogg", ".ogg", OggMagic),
            ".mp4" or ".m4a" => InspectMp4Audio(fileName, content, sizeBytes),
            _ => throw new UnsupportedMediaTypeException("This file type is not allowed.")
        };

        EnsureDeclaredMime(declaredContentType, inspected.ContentType, inspected.Extension);
        return inspected;
    }

    private static ChatInspectedFile InspectImage(
        string fileName,
        ReadOnlySpan<byte> content,
        long sizeBytes,
        string mediaKind,
        string contentType,
        byte[] magic,
        TryReadSize readSize)
    {
        if (sizeBytes > ChatAttachmentRules.MaxImageBytes)
        {
            throw new PayloadTooLargeException("Image exceeds the 10 MiB limit.");
        }

        if (!StartsWith(content, magic))
        {
            throw new UnsupportedMediaTypeException("File content does not match the image type.");
        }

        if (!readSize(content, out var width, out var height))
        {
            throw new UnsupportedMediaTypeException("Image dimensions could not be read.");
        }

        EnsureMegapixelLimit(width, height);
        _ = fileName;
        _ = mediaKind;
        return new ChatInspectedFile(ChatMediaKind.Image, contentType, Path.GetExtension(fileName).ToLowerInvariant(), width, height);
    }

    private static ChatInspectedFile InspectWebp(string fileName, ReadOnlySpan<byte> content, long sizeBytes)
    {
        if (sizeBytes > ChatAttachmentRules.MaxImageBytes)
        {
            throw new PayloadTooLargeException("Image exceeds the 10 MiB limit.");
        }

        if (content.Length < 16 || !StartsWith(content, RiffMagic) || !content[8..12].SequenceEqual(WebpMagic))
        {
            throw new UnsupportedMediaTypeException("File content does not match the image type.");
        }

        if (!TryReadWebpSize(content, out var width, out var height))
        {
            throw new UnsupportedMediaTypeException("Image dimensions could not be read.");
        }

        EnsureMegapixelLimit(width, height);
        return new ChatInspectedFile(ChatMediaKind.Image, "image/webp", ".webp", width, height);
    }

    private static ChatInspectedFile InspectFixed(
        string fileName,
        ReadOnlySpan<byte> content,
        long sizeBytes,
        string mediaKind,
        string contentType,
        string extension,
        byte[] magic,
        long maxBytes)
    {
        if (sizeBytes > maxBytes)
        {
            throw new PayloadTooLargeException("File exceeds the allowed size.");
        }

        if (!StartsWith(content, magic))
        {
            throw new UnsupportedMediaTypeException("File content does not match the selected type.");
        }

        _ = fileName;
        return new ChatInspectedFile(mediaKind, contentType, extension, null, null);
    }

    private static ChatInspectedFile InspectAudio(
        string fileName,
        ReadOnlySpan<byte> content,
        long sizeBytes,
        string contentType,
        string extension,
        byte[] magic)
    {
        if (sizeBytes > ChatAttachmentRules.MaxAudioBytes)
        {
            throw new PayloadTooLargeException("Audio exceeds the 15 MiB limit.");
        }

        if (!StartsWith(content, magic))
        {
            throw new UnsupportedMediaTypeException("File content does not match the audio type.");
        }

        _ = fileName;
        return new ChatInspectedFile(ChatMediaKind.Audio, contentType, extension, null, null);
    }

    private static ChatInspectedFile InspectMp4Audio(string fileName, ReadOnlySpan<byte> content, long sizeBytes)
    {
        if (sizeBytes > ChatAttachmentRules.MaxAudioBytes)
        {
            throw new PayloadTooLargeException("Audio exceeds the 15 MiB limit.");
        }

        if (content.Length < 12 || !content[4..8].SequenceEqual(FtypMagic))
        {
            throw new UnsupportedMediaTypeException("File content does not match the audio type.");
        }

        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var contentType = extension == ".m4a" ? "audio/mp4" : "audio/mp4";
        return new ChatInspectedFile(ChatMediaKind.Audio, contentType, extension, null, null);
    }

    private static ChatInspectedFile InspectZipDocument(
        string fileName,
        ReadOnlySpan<byte> content,
        long sizeBytes,
        string contentType,
        string extension)
    {
        if (sizeBytes > ChatAttachmentRules.MaxDocumentBytes)
        {
            throw new PayloadTooLargeException("File exceeds the 20 MiB limit.");
        }

        if (!StartsWith(content, ZipMagic))
        {
            throw new UnsupportedMediaTypeException("Office files must be valid Open XML packages.");
        }

        _ = fileName;
        return new ChatInspectedFile(ChatMediaKind.Document, contentType, extension, null, null);
    }

    private static ChatInspectedFile InspectText(string fileName, ReadOnlySpan<byte> content, long sizeBytes)
    {
        if (sizeBytes > ChatAttachmentRules.MaxDocumentBytes)
        {
            throw new PayloadTooLargeException("File exceeds the 20 MiB limit.");
        }

        var probe = content.Length > 8192 ? content[..8192] : content;
        if (probe.IndexOf((byte)0) >= 0)
        {
            throw new UnsupportedMediaTypeException("Text files cannot contain binary data.");
        }

        _ = fileName;
        return new ChatInspectedFile(ChatMediaKind.Document, "text/plain", ".txt", null, null);
    }

    private static void EnsureMegapixelLimit(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            throw new UnsupportedMediaTypeException("Image dimensions are invalid.");
        }

        var megapixels = (width * (long)height) / 1_000_000d;
        if (megapixels > ChatAttachmentRules.MaxImageMegapixels)
        {
            throw new PayloadTooLargeException("Image exceeds the 25 megapixel limit.");
        }
    }

    private delegate bool TryReadSize(ReadOnlySpan<byte> content, out int width, out int height);

    private static bool TryReadPngSize(ReadOnlySpan<byte> content, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (content.Length < 24)
        {
            return false;
        }

        width = BinaryPrimitives.ReadInt32BigEndian(content[16..20]);
        height = BinaryPrimitives.ReadInt32BigEndian(content[20..24]);
        return true;
    }

    private static bool TryReadJpegSize(ReadOnlySpan<byte> content, out int width, out int height)
    {
        width = 0;
        height = 0;
        var index = 2;
        while (index + 9 < content.Length)
        {
            if (content[index] != 0xFF)
            {
                index++;
                continue;
            }

            var marker = content[index + 1];
            if (marker == 0xC0 || marker == 0xC1 || marker == 0xC2)
            {
                height = BinaryPrimitives.ReadUInt16BigEndian(content[(index + 5)..(index + 7)]);
                width = BinaryPrimitives.ReadUInt16BigEndian(content[(index + 7)..(index + 9)]);
                return true;
            }

            if (index + 3 >= content.Length)
            {
                return false;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(content[(index + 2)..(index + 4)]);
            index += 2 + length;
        }

        return false;
    }

    private static bool TryReadWebpSize(ReadOnlySpan<byte> content, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (content.Length < 30)
        {
            return false;
        }

        var fourcc = Encoding.ASCII.GetString(content[12..16]);
        if (fourcc == "VP8X" && content.Length >= 30)
        {
            width = 1 + (content[24] | (content[25] << 8) | (content[26] << 16));
            height = 1 + (content[27] | (content[28] << 8) | (content[29] << 16));
            return true;
        }

        if (fourcc == "VP8 " && content.Length >= 30)
        {
            width = BinaryPrimitives.ReadUInt16LittleEndian(content[26..28]) & 0x3FFF;
            height = BinaryPrimitives.ReadUInt16LittleEndian(content[28..30]) & 0x3FFF;
            return true;
        }

        if (fourcc == "VP8L" && content.Length >= 25)
        {
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(content[21..25]);
            width = (int)((bits & 0x3FFF) + 1);
            height = (int)(((bits >> 14) & 0x3FFF) + 1);
            return true;
        }

        return false;
    }

    private static bool StartsWith(ReadOnlySpan<byte> content, byte[] magic)
        => content.Length >= magic.Length && content[..magic.Length].SequenceEqual(magic);

    private static void EnsureDeclaredMime(string declaredContentType, string expectedContentType, string extension)
    {
        if (string.IsNullOrWhiteSpace(declaredContentType))
        {
            return;
        }

        var declared = declaredContentType.Split(';', 2)[0].Trim();
        if (declared.Length == 0 || declared.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (ForbiddenMimes.Contains(declared))
        {
            throw new UnsupportedMediaTypeException("This file type is not allowed.");
        }

        if (declared.Equals(expectedContentType, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var aliases = AliasesFor(extension);
        if (aliases.Any(alias => declared.Equals(alias, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        throw new UnsupportedMediaTypeException("File content does not match the selected type.");
    }

    private static readonly HashSet<string> ForbiddenMimes = new(StringComparer.OrdinalIgnoreCase)
    {
        "text/html",
        "application/xhtml+xml",
        "image/svg+xml",
        "application/javascript",
        "text/javascript",
        "application/x-msdownload",
        "application/x-dosexec",
        "application/x-7z-compressed",
        "application/gzip",
        "application/x-gzip",
        "application/x-tar",
        "application/x-gtar"
    };

    private static string[] AliasesFor(string extension)
        => extension switch
        {
            ".jpg" or ".jpeg" or ".jfif" => ["image/jpg", "image/pjpeg", "image/jfif"],
            ".zip" => ["application/x-zip-compressed", "application/x-zip"],
            ".rar" => ["application/x-rar-compressed", "application/x-rar"],
            ".docx" => ["application/zip", "application/msword"],
            ".xlsx" => ["application/zip", "application/vnd.ms-excel"],
            ".pptx" => ["application/zip", "application/vnd.ms-powerpoint"],
            ".txt" => ["text/plain; charset=utf-8"],
            ".webm" => ["video/webm", "audio/webm"],
            ".ogg" or ".oga" => ["application/ogg", "audio/ogg", "audio/vorbis"],
            ".mp4" => ["video/mp4", "audio/mp4", "application/mp4"],
            ".m4a" => ["audio/mp4", "audio/x-m4a", "audio/aac"],
            _ => []
        };
}
