using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TuteClass.IntegrationTests.Infrastructure;

/// <summary>
/// Đọc thư do API gửi qua SMTP (Mailpit). Dùng để lấy token xác minh email / đặt lại mật khẩu.
/// API Mailpit: GET /api/v1/search?query=to:"x", GET /api/v1/message/{id}.
/// </summary>
public static class Mailpit
{
    private static readonly HttpClient Http = new() { BaseAddress = new Uri(TestEnv.MailpitUrl) };

    /// <summary>Chờ tới khi có thư gửi tới <paramref name="to"/> có subject chứa <paramref name="subjectContains"/>; trả về nội dung HTML+Text.</summary>
    public static async Task<string> WaitForMessageAsync(string to, string? subjectContains = null, int timeoutSeconds = 20)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (DateTime.UtcNow < deadline)
        {
            var search = await Http.GetFromJsonAsync<JsonNode>($"/api/v1/search?query={Uri.EscapeDataString($"to:\"{to}\"")}");
            var messages = search?["messages"]?.AsArray() ?? [];
            foreach (var m in messages)
            {
                var subject = m?["Subject"]?.GetValue<string>() ?? "";
                if (subjectContains is not null && !subject.Contains(subjectContains, StringComparison.OrdinalIgnoreCase)) continue;
                var id = m!["ID"]!.GetValue<string>();
                var full = await Http.GetFromJsonAsync<JsonNode>($"/api/v1/message/{id}");
                return (full?["HTML"]?.GetValue<string>() ?? "") + "\n" + (full?["Text"]?.GetValue<string>() ?? "");
            }
            await Task.Delay(500);
        }
        throw new TimeoutException($"Không thấy email gửi tới {to} (subject~'{subjectContains}') sau {timeoutSeconds}s.");
    }

    /// <summary>Lấy giá trị query string (vd token, email) từ link đầu tiên trong thư có chứa <paramref name="path"/>.</summary>
    public static string ExtractQueryParam(string body, string path, string param)
    {
        var link = Regex.Match(body, $@"https?://[^\s""'<>]*{Regex.Escape(path)}\?[^\s""'<>]+");
        link.Success.Should().BeTrue($"thư phải chứa link {path}");
        var url = System.Net.WebUtility.HtmlDecode(link.Value);
        var query = new Uri(url).Query.TrimStart('?').Split('&')
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p.Length > 1 ? p[1] : ""), StringComparer.OrdinalIgnoreCase);
        query.Should().ContainKey(param);
        return query[param];
    }
}
