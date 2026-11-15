using System.Text;
using FluentAssertions;
using Moq;
using TuteClass.Application.Services.AiCredits;
using TuteClass.Infrastructure.ExternalServices.Ai;
using TuteClass.Infrastructure.Messaging;

namespace TuteClass.Application.UnitTests.Infrastructure;

public sealed class AiUsageHeadersTests
{
    [Fact]
    public void Parse_AmqpHeaders_ReadsByteArrayValuesAndRequestId()
    {
        var requestId = Guid.NewGuid();
        var headers = new Dictionary<string, object>
        {
            [AiUsageHeaders.InputTokens] = Encoding.UTF8.GetBytes("1200"),
            [AiUsageHeaders.OutputTokens] = Encoding.UTF8.GetBytes("300"),
            [AiUsageHeaders.CachedTokens] = 100,
            [AiUsageHeaders.CostUsd] = Encoding.UTF8.GetBytes("0.00125000"),
            [AiUsageHeaders.UnpricedTokens] = Encoding.UTF8.GetBytes("0"),
            [AiUsageHeaders.RequestId] = Encoding.UTF8.GetBytes(requestId.ToString()),
        };

        var usage = AiUsageHeaders.Parse(headers);

        usage.Should().Be(new AiUsage(1200, 300, 100, 0.00125m, 0));
        AiUsageHeaders.ParseRequestId(headers).Should().Be(requestId);
    }

    [Fact]
    public void Parse_WithoutUsageHeaders_ReturnsNull()
    {
        AiUsageHeaders.Parse(new Dictionary<string, object> { ["schema-version"] = 1 }).Should().BeNull();
        AiUsageHeaders.Parse((IDictionary<string, object>?)null).Should().BeNull();
        AiUsageHeaders.ParseRequestId(new Dictionary<string, object>()).Should().BeNull();
    }

    [Fact]
    public async Task CaptureHandler_RecordsHttpResponseUsageIntoScope()
    {
        var response = new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        response.Headers.Add(AiUsageHeaders.InputTokens, "40");
        response.Headers.Add(AiUsageHeaders.OutputTokens, "10");
        response.Headers.Add(AiUsageHeaders.CostUsd, "0.0004");
        var handler = new AiUsageCaptureHandler { InnerHandler = new StubHandler(response) };
        using var client = new HttpClient(handler);

        using var scope = AiUsageScope.Begin();
        await client.GetAsync("http://ai.local/x");

        scope.Reported.Should().BeTrue();
        scope.Usage.TotalTokens.Should().Be(50);
        scope.Usage.CostUsd.Should().Be(0.0004m);
    }

    [Theory]
    [InlineData("ai.assignment.generate.completed", "completed", true)]
    [InlineData("exam.import.completed.v1", "completed", true)]
    [InlineData("submission.grading.failed.v1", "failed", true)]
    [InlineData("exam.import.progressed.v1", "completed", false)]
    [InlineData("ai.visual.generate.decided", "completed", false)]
    public void IsTerminal_MatchesCompletedAndFailedKeys(string routingKey, string outcome, bool expected)
        => AiCreditEventSettlement.IsTerminal(routingKey, outcome).Should().Be(expected);

    [Fact]
    public async Task Hold_DisposedWithoutKeep_ReturnsCredits_KeptHoldDoesNot()
    {
        var service = new Mock<IAiCreditService>();
        service.Setup(s => s.ReserveAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Guid.NewGuid);
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        await using (await AiCreditHold.ReserveAsync(service.Object, Guid.NewGuid(), "Test", 0, Guid.NewGuid(), logger, default))
        {
        }

        await using (var kept = await AiCreditHold.ReserveAsync(service.Object, Guid.NewGuid(), "Test", 0, Guid.NewGuid(), logger, default))
        {
            kept.Keep();
        }

        service.Verify(s => s.ReleaseAsync(It.IsAny<Guid>(), AiUsage.None, It.IsAny<CancellationToken>()), Times.Once);
    }

    private sealed class StubHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(response);
    }
}
