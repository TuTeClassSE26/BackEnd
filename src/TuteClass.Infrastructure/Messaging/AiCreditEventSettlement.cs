using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client.Events;
using TuteClass.Application.Services.AiCredits;
using TuteClass.Infrastructure.ExternalServices.Ai;

namespace TuteClass.Infrastructure.Messaging;

/// <summary>
/// Settles the AI credit hold of a queued job from its terminal event. AI-Services echoes the
/// backend command's message id (the outbox id the hold was keyed on) and the job's usage in headers.
/// </summary>
public static class AiCreditEventSettlement
{
    public static async Task TrySettleAsync(
        IServiceProvider services,
        BasicDeliverEventArgs delivery,
        ILogger logger,
        CancellationToken ct)
    {
        var succeeded = IsTerminal(delivery.RoutingKey, "completed");
        if (!succeeded && !IsTerminal(delivery.RoutingKey, "failed")) return;

        var headers = delivery.BasicProperties?.Headers;
        var requestId = AiUsageHeaders.ParseRequestId(headers);
        if (requestId is null) return;

        try
        {
            using var scope = services.CreateScope();
            var credits = scope.ServiceProvider.GetRequiredService<IAiCreditService>();
            await credits.CompleteJobAsync(requestId.Value, AiUsageHeaders.Parse(headers), succeeded, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Billing must not block the job result; the expiry job returns an unsettled hold.
            logger.LogError(ex, "Failed to settle AI credits for request {RequestId} ({RoutingKey}).",
                requestId, delivery.RoutingKey);
        }
    }

    public static bool IsTerminal(string routingKey, string outcome)
        => routingKey.EndsWith("." + outcome, StringComparison.Ordinal)
           || routingKey.Contains("." + outcome + ".", StringComparison.Ordinal);
}
