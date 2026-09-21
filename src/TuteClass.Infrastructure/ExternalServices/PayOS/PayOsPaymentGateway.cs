using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PayOS;
using PayOS.Exceptions;
using PayOS.Models;
using PayOS.Models.V2.PaymentRequests;
using PayOS.Models.Webhooks;
using BadRequestException = TuteClass.Application.Common.Exceptions.BadRequestException;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Models.Payments;

namespace TuteClass.Infrastructure.ExternalServices.PayOS;

public sealed class PayOsPaymentGateway(IOptions<PayOsOptions> options, HttpClient httpClient) : IPaymentGateway
{
    private PayOSClient? client;
    public bool IsEnabled => options.Value.Enabled;
    private PayOSClient Client()
    {
        if (!IsEnabled) throw new ConflictException("Thanh toán PayOS chưa được bật.", "PAYMENT_UNAVAILABLE");
        return client ??= new PayOSClient(new PayOSOptions
        {
            ClientId = options.Value.ClientId, ApiKey = options.Value.ApiKey,
            ChecksumKey = options.Value.ChecksumKey, MaxRetries = 0, TimeoutMs = 15000, HttpClient = httpClient
        });
    }

    public async Task<PaymentLinkResult> CreateAsync(PaymentLinkInput input, CancellationToken ct)
    {
        try
        {
            var response = await Client().PaymentRequests.CreateAsync(new CreatePaymentLinkRequest
            {
                OrderCode = input.OrderCode, Amount = input.AmountVnd, Description = "TUTECLASS",
                ReturnUrl = options.Value.ReturnUrl, CancelUrl = options.Value.CancelUrl,
                ExpiredAt = (int)new DateTimeOffset(input.ExpiresAt).ToUnixTimeSeconds()
            }, new RequestOptions<CreatePaymentLinkRequest> { CancellationToken = ct });
            return new(response.OrderCode, response.PaymentLinkId, response.Status.ToString().ToUpperInvariant(),
                response.Amount, 0, response.CheckoutUrl, []);
        }
        catch (PayOSException)
        {
            // Includes duplicate OrderCode after a concurrent create or a timeout on the previous attempt.
            return await GetAsync(input.OrderCode, ct) ?? throw Unavailable();
        }
    }

    public async Task<PaymentLinkResult?> GetAsync(long orderCode, CancellationToken ct)
    {
        try { return Map(await Client().PaymentRequests.GetAsync(orderCode, new RequestOptions { CancellationToken = ct })); }
        catch (ApiException ex) when (ex.ErrorCode is "101" or "231") { return null; }
        catch (PayOSException) { throw Unavailable(); }
    }

    public async Task<PaymentLinkResult> CancelAsync(long orderCode, CancellationToken ct)
    {
        try { return Map(await Client().PaymentRequests.CancelAsync(orderCode, "Teacher cancelled", new RequestOptions<CancelPaymentLinkRequest> { CancellationToken = ct })); }
        catch (PayOSException) { throw Unavailable(); }
    }

    public async Task<VerifiedPaymentWebhook> VerifyWebhookAsync(string json, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var body = JsonSerializer.Deserialize<Webhook>(json) ?? throw new JsonException();
            var data = await Client().Webhooks.VerifyAsync(body);
            if (data.Currency != "VND") throw new BadRequestException("Tiền tệ không hợp lệ.");
            return new(data.OrderCode, data.PaymentLinkId, body.Success && data.Code == "00");
        }
        catch (Exception ex) when (ex is JsonException or WebhookException or ArgumentException)
        { throw new BadRequestException("Webhook PayOS không hợp lệ.", "INVALID_PAYMENT_WEBHOOK"); }
    }

    private static PaymentLinkResult Map(PaymentLink link) => new(link.OrderCode, link.Id,
        link.Status.ToString().ToUpperInvariant(), link.Amount, link.AmountPaid, $"https://pay.payos.vn/web/{Uri.EscapeDataString(link.Id)}",
        (link.Transactions ?? []).Select(x => new GatewayTransaction(x.Reference, x.Amount, "VND", ParseTime(x.TransactionDateTime))).ToList());

    private static DateTime ParseTime(string value)
    {
        if (DateTimeOffset.TryParseExact(value, ["yyyy-MM-dd HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:sszzz", "O"], CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var offset)) return offset.UtcDateTime;
        // Bank timestamps without an offset in payOS are Vietnam civil time, never server local time.
        var local = DateTime.ParseExact(value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        return new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeSpan.FromHours(7)).UtcDateTime;
    }

    private static ConflictException Unavailable() => new("Chưa xác minh được thanh toán. Vui lòng thử lại với cùng đơn hàng.", "PAYMENT_PROVIDER_UNAVAILABLE");
}
