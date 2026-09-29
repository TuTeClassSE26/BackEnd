using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Infrastructure.ExternalServices.PayOS;

namespace TuteClass.Application.UnitTests.Services.Subscriptions;

public sealed class PayOsGatewayTests
{
    [Theory]
    [InlineData("101")]
    [InlineData("231")]
    public async Task MissingPayment_ReturnsNullSoOrderCreationCanProceed(string code)
    {
        using var http = new HttpClient(new ResponseHandler(code));
        var gateway = Create(http);
        (await gateway.GetAsync(123, default)).Should().BeNull();
        // A payment flow looks up the order before creating/refreshing it with the same gateway.
        (await gateway.GetAsync(123, default)).Should().BeNull();
    }

    [Fact]
    public async Task OtherProviderErrors_DoNotCountAsMissingPayments()
    {
        using var http = new HttpClient(new ResponseHandler("201"));
        await Create(http).Invoking(x => x.GetAsync(123, default)).Should().ThrowAsync<ConflictException>();
    }

    private static PayOsPaymentGateway Create(HttpClient http) => new(Options.Create(new PayOsOptions
        { Enabled = true, ClientId = "test", ApiKey = "test", ChecksumKey = "test" }), http);

    private sealed class ResponseHandler(string code) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""{"code":"{{code}}","desc":"Provider error","data":null}""", Encoding.UTF8, "application/json")
            });
    }
}
