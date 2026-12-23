using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Infrastructure.ExternalServices.PayOS;

namespace TuteClass.Application.UnitTests.Services.Subscriptions;

public sealed class PayOsWebhookTests
{
    private const string Key = "unit-test-checksum-key";
    private static PayOsPaymentGateway Gateway() => new(Options.Create(new PayOsOptions
        { Enabled = true, ClientId = "test", ApiKey = "test", ChecksumKey = Key }), new HttpClient());

    private static string Payload(bool tamper)
    {
        var data = new SortedDictionary<string, object>(StringComparer.Ordinal)
        {
            ["orderCode"] = 123, ["amount"] = 100000, ["description"] = "TUTECLASS", ["accountNumber"] = "123456",
            ["reference"] = "test-ref", ["transactionDateTime"] = "2026-09-18 15:00:00", ["currency"] = "VND",
            ["paymentLinkId"] = "test-link", ["code"] = "00", ["desc"] = "success",
            ["counterAccountBankId"] = "", ["counterAccountBankName"] = "", ["counterAccountName"] = "",
            ["counterAccountNumber"] = "", ["virtualAccountName"] = "", ["virtualAccountNumber"] = ""
        };
        var canonical = string.Join("&", data.Select(x => $"{x.Key}={x.Value}"));
        var signature = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Key), Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
        if (tamper) data["amount"] = 1;
        return JsonSerializer.Serialize(new { code = "00", desc = "success", success = true, data, signature });
    }

    [Fact]
    public async Task ValidSignature_IsVerifiedByOfficialSdk()
    {
        var result = await Gateway().VerifyWebhookAsync(Payload(false), default);
        result.Success.Should().BeTrue(); result.OrderCode.Should().Be(123); result.PaymentLinkId.Should().Be("test-link");
    }

    [Fact]
    public async Task TamperedAmount_IsRejected()
        => await Gateway().Invoking(x => x.VerifyWebhookAsync(Payload(true), default)).Should().ThrowAsync<BadRequestException>();
}
