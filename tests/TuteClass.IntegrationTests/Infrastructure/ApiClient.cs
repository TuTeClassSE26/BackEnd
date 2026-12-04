using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TuteClass.IntegrationTests.Infrastructure;

/// <summary>
/// HttpClient mỏng gọi API thật. Mỗi instance giữ token của một người dùng.
/// Trả về <see cref="ApiResponse"/> để test tự assert status code và body.
/// </summary>
public sealed class ApiClient : IDisposable
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;

    public string? AccessToken { get; private set; }
    public string? RefreshToken { get; private set; }
    public string? Email { get; private set; }

    public ApiClient()
    {
        _http = new HttpClient { BaseAddress = new Uri(TestEnv.ApiBaseUrl), Timeout = TimeSpan.FromSeconds(60) };
    }

    public static async Task<ApiClient> LoginAsync(string email, string password = TestEnv.SeedPassword)
    {
        var client = new ApiClient();
        var res = await client.PostAsync("/api/auth/login", new { email, password });
        res.Status.Should().Be(HttpStatusCode.OK, $"đăng nhập {email} phải thành công. Body: {res.Raw}");
        client.UseTokens(res.Body!);
        client.Email = email;
        return client;
    }

    public void UseTokens(JsonNode authBody)
    {
        AccessToken = authBody["accessToken"]?.GetValue<string>();
        RefreshToken = authBody["refreshToken"]?.GetValue<string>();
        _http.DefaultRequestHeaders.Authorization =
            AccessToken is null ? null : new AuthenticationHeaderValue("Bearer", AccessToken);
    }

    public void ClearToken() => _http.DefaultRequestHeaders.Authorization = null;

    public Task<ApiResponse> GetAsync(string url) => SendAsync(new HttpRequestMessage(HttpMethod.Get, url));
    public Task<ApiResponse> DeleteAsync(string url) => SendAsync(new HttpRequestMessage(HttpMethod.Delete, url));
    public Task<ApiResponse> PostAsync(string url, object? body = null) => SendJson(HttpMethod.Post, url, body);
    public Task<ApiResponse> PutAsync(string url, object? body = null) => SendJson(HttpMethod.Put, url, body);
    public Task<ApiResponse> PatchAsync(string url, object? body = null) => SendJson(HttpMethod.Patch, url, body);

    public Task<ApiResponse> PostMultipartAsync(string url, MultipartFormDataContent content) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Post, url) { Content = content });

    public async Task<(HttpStatusCode Status, byte[] Bytes, string? ContentType)> GetBytesAsync(string url)
    {
        using var res = await _http.GetAsync(url);
        return (res.StatusCode, await res.Content.ReadAsByteArrayAsync(), res.Content.Headers.ContentType?.MediaType);
    }

    private Task<ApiResponse> SendJson(HttpMethod method, string url, object? body)
    {
        var req = new HttpRequestMessage(method, url);
        if (body is not null) req.Content = JsonContent.Create(body, options: Json);
        return SendAsync(req);
    }

    private async Task<ApiResponse> SendAsync(HttpRequestMessage req)
    {
        using (req)
        using (var res = await _http.SendAsync(req))
        {
            var raw = await res.Content.ReadAsStringAsync();
            JsonNode? node = null;
            if (!string.IsNullOrWhiteSpace(raw))
            {
                try { node = JsonNode.Parse(raw); } catch (JsonException) { /* body không phải JSON */ }
            }
            return new ApiResponse(res.StatusCode, node, raw, $"{req.Method} {req.RequestUri}");
        }
    }

    public void Dispose() => _http.Dispose();
}

public sealed record ApiResponse(HttpStatusCode Status, JsonNode? Body, string Raw, string Request)
{
    /// <summary>Assert status và trả về body (kèm request + body trong message khi fail).</summary>
    public JsonNode ShouldBe(HttpStatusCode expected)
    {
        Status.Should().Be(expected, $"{Request} -> {Truncate(Raw)}");
        return Body ?? new JsonObject();
    }

    public ApiResponse ShouldBeSuccess()
    {
        ((int)Status).Should().BeInRange(200, 299, $"{Request} -> {Truncate(Raw)}");
        return this;
    }

    /// <summary>Mã lỗi nghiệp vụ trong body (vd Schedule.Pattern.NoOccurrences).</summary>
    public string? ErrorCode => Body?["code"]?.GetValue<string>();

    public Guid Id(string field = "id") => Guid.Parse(Body![field]!.GetValue<string>());

    private static string Truncate(string s) => s.Length > 800 ? s[..800] + "…" : s;
}
