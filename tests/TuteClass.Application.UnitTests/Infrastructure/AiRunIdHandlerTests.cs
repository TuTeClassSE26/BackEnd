using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using TuteClass.Infrastructure.ExternalServices.Ai;
using Xunit;

namespace TuteClass.Application.UnitTests.Infrastructure;

public class AiRunIdHandlerTests
{
    [Fact]
    public async Task Calls_of_one_request_share_the_run_id()
    {
        var recorder = new Recorder();
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { TraceIdentifier = "press-1" } };
        using var client = new HttpClient(new AiRunIdHandler(accessor) { InnerHandler = recorder });

        await client.GetAsync("http://ai/content");
        await client.GetAsync("http://ai/hints");

        recorder.RunIds.Should().Equal("press-1", "press-1");
    }

    [Fact]
    public async Task Calls_outside_a_request_send_no_run_id()
    {
        var recorder = new Recorder();
        using var client = new HttpClient(new AiRunIdHandler(new HttpContextAccessor()) { InnerHandler = recorder });

        await client.GetAsync("http://ai/content");

        recorder.RunIds.Should().Equal((string?)null);
    }

    private sealed class Recorder : HttpMessageHandler
    {
        public List<string?> RunIds { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RunIds.Add(request.Headers.TryGetValues(AiRunIdHandler.HeaderName, out var values) ? values.Single() : null);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
