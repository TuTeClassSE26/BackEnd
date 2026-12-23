using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments.Helpers;

public static class EssayAnswerInput
{
    /// <summary>Number of images <see cref="ResolveAsync"/> would send to OCR for this answer.</summary>
    public static int OcrImageCount(StudentAnswer? answer)
    {
        if (answer is null) return 0;
        var text = answer.AnswerText?.Trim() ?? string.Empty;
        var inline = text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase);
        var attached = answer.Attachments.Count(a => !a.IsDeleted &&
            a.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase));
        return (inline ? 1 : 0) + attached;
    }

    public static async Task<string> ResolveAsync(StudentAnswer? answer, IEssayGradingAiClient ai,
        IObjectStorageService storage, string bucket, CancellationToken cancellationToken = default)
    {
        var text = answer?.AnswerText?.Trim() ?? string.Empty;
        if (text == "(Học sinh chưa nhập bài làm)") text = string.Empty;
        var sources = new List<string>();
        if (text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            sources.Add(text);
            text = string.Empty;
        }
        foreach (var image in answer?.Attachments.Where(a => !a.IsDeleted &&
                     a.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) ?? [])
            sources.Add(await storage.GetPresignedUrlAsync(bucket, image.ObjectKey, TimeSpan.FromMinutes(5), cancellationToken));

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(text)) parts.Add(text);
        foreach (var source in sources.Distinct(StringComparer.Ordinal))
        {
            var base64 = source.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase);
            var result = await ai.OcrStudentAnswerAsync(new(ImageUrl: base64 ? null : source,
                ImageBase64: base64 ? source : null), cancellationToken);
            if (result is null || string.IsNullOrWhiteSpace(result.RawText))
                throw new ServiceUnavailableException("OCR không nhận diện được nội dung bài làm.");
            var extracted = result.RawText.Trim();
            if (!parts.Contains(extracted, StringComparer.Ordinal)) parts.Add(extracted);
        }
        if (parts.Count == 0)
            throw new BadRequestException("Bài làm đang trống hoặc chưa nhận diện được nội dung. Không thể chấm bằng AI.");
        return string.Join("\n\n", parts);
    }
}
