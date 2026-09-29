using System.Text.RegularExpressions;

namespace TuteClass.Application.Services.Communication.Helpers;

public sealed record ExtractedChatLink(string Url, string Host, string Title);

public static partial class ChatHttpLinkExtractor
{
    public const int MaxUrlLength = 2048;
    public const int MaxTitleLength = 256;
    public const int MaxLinksPerMessage = 10;

    [GeneratedRegex(@"https?://[^\s<>""'`]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HttpUrlPattern();

    public static IReadOnlyList<ExtractedChatLink> Extract(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var results = new List<ExtractedChatLink>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in HttpUrlPattern().Matches(text))
        {
            var raw = match.Value.TrimEnd(')', ',', '.', ';', '!', '?');
            if (!TryCreate(raw, out var link) || !seen.Add(link.Url))
            {
                continue;
            }

            results.Add(link);
            if (results.Count >= MaxLinksPerMessage)
            {
                break;
            }
        }

        return results;
    }

    private static bool TryCreate(string raw, out ExtractedChatLink link)
    {
        link = null!;
        if (raw.Length is 0 or > MaxUrlLength)
        {
            return false;
        }

        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrWhiteSpace(uri.Host))
        {
            return false;
        }

        var host = uri.Host;
        var title = TitleFrom(uri, host);
        link = new ExtractedChatLink(raw, host, title);
        return true;
    }

    private static string TitleFrom(Uri uri, string host)
    {
        var path = uri.AbsolutePath.Trim('/');
        if (string.IsNullOrEmpty(path))
        {
            return Truncate(host, MaxTitleLength);
        }

        var slash = path.LastIndexOf('/');
        var segment = slash >= 0 ? path[(slash + 1)..] : path;
        if (string.IsNullOrEmpty(segment))
        {
            return Truncate(host, MaxTitleLength);
        }

        try
        {
            segment = Uri.UnescapeDataString(segment);
        }
        catch (UriFormatException)
        {
            // Keep the raw path segment.
        }

        return Truncate(segment, MaxTitleLength);
    }

    private static string Truncate(string value, int max)
        => value.Length <= max ? value : value[..max];
}
