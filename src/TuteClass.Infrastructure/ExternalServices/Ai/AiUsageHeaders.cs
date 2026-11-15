using System.Globalization;
using System.Text;
using TuteClass.Application.Services.AiCredits;

namespace TuteClass.Infrastructure.ExternalServices.Ai;

/// <summary>Parses the x-ai-* usage headers that AI-Services adds to responses and job events.</summary>
public static class AiUsageHeaders
{
    public const string InputTokens = "x-ai-input-tokens";
    public const string OutputTokens = "x-ai-output-tokens";
    public const string CachedTokens = "x-ai-cached-tokens";
    public const string CostUsd = "x-ai-cost-usd";
    public const string UnpricedTokens = "x-ai-unpriced-tokens";
    public const string RequestId = "x-ai-request-id";

    public static AiUsage? Parse(Func<string, string?> read)
    {
        var input = read(InputTokens);
        if (input is null) return null;
        return new AiUsage(
            Int(input),
            Int(read(OutputTokens)),
            Int(read(CachedTokens)),
            decimal.TryParse(read(CostUsd), NumberStyles.Float, CultureInfo.InvariantCulture, out var cost) && cost > 0 ? cost : 0m,
            Int(read(UnpricedTokens)));
    }

    public static AiUsage? Parse(HttpResponseMessage response)
        => Parse(name => response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null);

    /// <summary>AMQP header values arrive as byte[] (strings) or numbers.</summary>
    public static AiUsage? Parse(IDictionary<string, object>? headers)
        => headers is null ? null : Parse(name => Read(headers, name));

    /// <summary>Backend message id of the AI command this event belongs to (its outbox id).</summary>
    public static Guid? ParseRequestId(IDictionary<string, object>? headers)
        => headers is not null && Guid.TryParse(Read(headers, RequestId), out var id) ? id : null;

    private static string? Read(IDictionary<string, object> headers, string name)
        => headers.TryGetValue(name, out var value)
            ? value switch
            {
                byte[] bytes => Encoding.UTF8.GetString(bytes),
                null => null,
                _ => Convert.ToString(value, CultureInfo.InvariantCulture),
            }
            : null;

    private static int Int(string? value)
        => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : 0;
}

/// <summary>Records the AI-Services usage of each HTTP call into the ambient <see cref="AiUsageScope"/>.</summary>
public sealed class AiUsageCaptureHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        var usage = AiUsageHeaders.Parse(response);
        if (usage is not null) AiUsageScope.Record(usage);
        return response;
    }
}
