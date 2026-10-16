using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using TuteClass.API.Middlewares;
using TuteClass.Application.Common.Exceptions;

namespace TuteClass.Application.UnitTests.API.Controllers;

public sealed class StemVisualApiContractTests
{
    [Fact]
    public async Task PublishBlockReturns422WithCamelCaseTypedIssues()
    {
        var context = new DefaultHttpContext(); context.Response.Body = new MemoryStream();
        var middleware = new ExceptionHandlingMiddleware(_ => throw new StemVisualValidationException("VISUAL_REQUIRED", "Hình bắt buộc."),
            NullLogger<ExceptionHandlingMiddleware>.Instance);
        await middleware.InvokeAsync(context);
        context.Response.StatusCode.Should().Be(422);
        context.Response.Body.Position = 0;
        using var result = await JsonDocument.ParseAsync(context.Response.Body);
        result.RootElement.GetProperty("issues")[0].GetProperty("code").GetString().Should().Be("VISUAL_REQUIRED");
    }

    [Fact]
    public async Task StaleActionReturns409WithCurrentSafeBindings()
    {
        var questionId = Guid.NewGuid();
        var context = new DefaultHttpContext(); context.Response.Body = new MemoryStream();
        var middleware = new ExceptionHandlingMiddleware(_ => throw new ConflictException("Stale.", "STEM_VISUAL_CONFLICT")
        { CurrentBindings = new { QuestionId = questionId, QuestionVersion = 2, QuestionSnapshotHash = new string('a', 64) } },
            NullLogger<ExceptionHandlingMiddleware>.Instance);
        await middleware.InvokeAsync(context);
        context.Response.StatusCode.Should().Be(409);
        context.Response.Body.Position = 0;
        using var result = await JsonDocument.ParseAsync(context.Response.Body);
        var current = result.RootElement.GetProperty("currentBindings");
        current.GetProperty("questionId").GetGuid().Should().Be(questionId);
        current.GetProperty("questionVersion").GetInt32().Should().Be(2);
        current.TryGetProperty("rawQuestion", out _).Should().BeFalse();
    }
}
