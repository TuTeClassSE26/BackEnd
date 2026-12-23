using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;
using TuteClass.API.Middlewares;
using TuteClass.Application.Common.Exceptions;

namespace TuteClass.Application.UnitTests.API.Middlewares;

public sealed class ExceptionHandlingMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_KnownClassImageRejection_ShouldLogWarningWithoutExceptionStack()
    {
        var logger = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new BadRequestException("Invalid image.", "ClassImage.ContentMismatch"),
            logger.Object);
        var context = CreateContext("trace-image-rejected");

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be((int)HttpStatusCode.BadRequest);
        var payload = await ReadResponseAsync(context);
        payload.GetProperty("traceId").GetString().Should().Be("trace-image-rejected");
        payload.GetProperty("code").GetString().Should().Be("ClassImage.ContentMismatch");

        var warning = FindLog(logger, LogLevel.Warning);
        warning.Should().NotBeNull();
        warning!.Value.Message.Should().Contain("TraceId=trace-image-rejected");
        warning.Value.Message.Should().Contain("Outcome=ClassImage.ContentMismatch");
        warning.Value.Exception.Should().BeNull();
        FindLog(logger, LogLevel.Error).Should().BeNull();
    }

    [Fact]
    public async Task InvokeAsync_UnexpectedFailure_ShouldLogErrorAndHideInternalMessageFromResponse()
    {
        var logger = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        var failure = new InvalidOperationException("database password must not reach the client");
        var middleware = new ExceptionHandlingMiddleware(_ => throw failure, logger.Object);
        var context = CreateContext("trace-server-error");

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be((int)HttpStatusCode.InternalServerError);
        var body = await ReadResponseBodyAsync(context);
        body.Should().NotContain(failure.Message);
        body.Should().Contain("trace-server-error");

        var error = FindLog(logger, LogLevel.Error);
        error.Should().NotBeNull();
        error!.Value.Exception.Should().BeSameAs(failure);
        error.Value.Message.Should().Contain("Outcome=InvalidOperationException");
    }

    [Fact]
    public async Task InvokeAsync_ForbiddenResponseWithoutException_ShouldStillBeTraceable()
    {
        var logger = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        var middleware = new ExceptionHandlingMiddleware(
            context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            },
            logger.Object);
        var context = CreateContext("trace-forbidden");

        await middleware.InvokeAsync(context);

        var warning = FindLog(logger, LogLevel.Warning);
        warning.Should().NotBeNull();
        warning!.Value.Message.Should().Contain("responded 403");
        warning.Value.Message.Should().Contain("Outcome=Forbidden");
        warning.Value.Message.Should().Contain("TraceId=trace-forbidden");
    }

    [Fact]
    public async Task InvokeAsync_DuplicateClassConflict_ShouldLogWarningWithBusinessOutcome()
    {
        var logger = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new ConflictException(
                "You already have a class with this name.",
                "Class.DuplicateName"),
            logger.Object);
        var context = CreateContext("trace-duplicate-class");

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status409Conflict);
        var payload = await ReadResponseAsync(context);
        payload.GetProperty("code").GetString().Should().Be("Class.DuplicateName");
        var warning = FindLog(logger, LogLevel.Warning);
        warning.Should().NotBeNull();
        warning!.Value.Message.Should().Contain("Outcome=Class.DuplicateName");
        warning.Value.Exception.Should().BeNull();
        FindLog(logger, LogLevel.Error).Should().BeNull();
    }

    [Fact]
    public async Task InvokeAsync_OptimisticConcurrencyConflict_ReturnsTyped409()
    {
        var logger = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new TransactionConflictException(
                "The record changed while this operation was in progress.",
                new InvalidOperationException()),
            logger.Object);
        var context = CreateContext("trace-concurrency");

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status409Conflict);
        var payload = await ReadResponseAsync(context);
        payload.GetProperty("code").GetString().Should().Be("ConcurrentUpdate");
        FindLog(logger, LogLevel.Warning)!.Value.Message.Should().Contain("Outcome=ConcurrentUpdate");
        FindLog(logger, LogLevel.Error).Should().BeNull();
    }

    private static DefaultHttpContext CreateContext(string traceId)
    {
        var context = new DefaultHttpContext
        {
            TraceIdentifier = traceId
        };
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/classes/images";
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static async Task<JsonElement> ReadResponseAsync(HttpContext context)
    {
        var body = await ReadResponseBodyAsync(context);
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }

    private static async Task<string> ReadResponseBodyAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, leaveOpen: true);
        return await reader.ReadToEndAsync();
    }

    private static (string Message, Exception? Exception)? FindLog(
        Mock<ILogger<ExceptionHandlingMiddleware>> logger,
        LogLevel level)
    {
        var invocation = logger.Invocations.FirstOrDefault(call =>
            call.Method.Name == nameof(ILogger.Log) &&
            call.Arguments[0] is LogLevel actualLevel &&
            actualLevel == level);

        return invocation is null
            ? null
            : (invocation.Arguments[2].ToString() ?? string.Empty, invocation.Arguments[3] as Exception);
    }
}
