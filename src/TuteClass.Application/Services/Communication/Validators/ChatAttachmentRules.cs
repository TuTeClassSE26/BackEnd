using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Communication.Validators;

public static class ChatAttachmentRules
{
    public const int MaxAttachmentsPerMessage = 5;
    public const long MaxImageBytes = 10L * 1024 * 1024;
    public const long MaxDocumentBytes = 20L * 1024 * 1024;
    public const long MaxArchiveBytes = 20L * 1024 * 1024;
    public const long MaxAudioBytes = 15L * 1024 * 1024;
    public const long MaxMessageTotalBytes = 40L * 1024 * 1024;
    public const int MaxImageMegapixels = 25;
    public const int MaxFileNameLength = 255;
    public const long MaxMultipartBytes = 41L * 1024 * 1024;

    public static long MaxBytesFor(string mediaKind)
        => mediaKind switch
        {
            ChatMediaKind.Image => MaxImageBytes,
            ChatMediaKind.Archive => MaxArchiveBytes,
            ChatMediaKind.Audio => MaxAudioBytes,
            _ => MaxDocumentBytes
        };
}
