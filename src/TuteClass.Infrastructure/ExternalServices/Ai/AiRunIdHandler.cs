using Microsoft.AspNetCore.Http;

namespace TuteClass.Infrastructure.ExternalServices.Ai;

/// <summary>
/// Sends one x-ai-run-id on every AI call made while serving the same request, so AI-Services
/// logs group them as one user action. Calls outside a request are left for AI-Services to number.
/// </summary>
public sealed class AiRunIdHandler(IHttpContextAccessor httpContextAccessor) : DelegatingHandler
{
    public const string HeaderName = "x-ai-run-id";

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var runId = httpContextAccessor.HttpContext?.TraceIdentifier;
        if (!string.IsNullOrEmpty(runId))
        {
            request.Headers.Remove(HeaderName);
            request.Headers.TryAddWithoutValidation(HeaderName, runId);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
