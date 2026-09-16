namespace TuteClass.Application.Services.Communication;

public sealed record ChatInspectedFile(
    string MediaKind,
    string ContentType,
    string Extension,
    int? Width,
    int? Height,
    int? DurationMs = null);

public interface IChatFileInspector
{
    ChatInspectedFile Inspect(string fileName, string declaredContentType, ReadOnlySpan<byte> content, long sizeBytes);
}
