using System.Diagnostics;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using TuteClass.Application.Common.Exceptions;

namespace TuteClass.API.Middlewares;

public sealed class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var startedTimestamp = Stopwatch.GetTimestamp();
        Exception? handledException = null;
        var traceId = GetTraceId(context);

        context.Response.OnStarting(() =>
        {
            context.Response.Headers.TryAdd("X-Trace-Id", traceId);
            return Task.CompletedTask;
        });

        try
        {
            try
            {
                await next(context);
            }
            catch (Exception exception)
            {
                handledException = exception;
                await HandleExceptionAsync(context, exception, traceId);
            }
        }
        finally
        {
            LogRequestCompleted(
                context,
                Stopwatch.GetElapsedTime(startedTimestamp).TotalMilliseconds,
                traceId,
                handledException);
        }
    }

    private static async Task HandleExceptionAsync(
        HttpContext context,
        Exception exception,
        string traceId)
    {
        var (statusCode, title, code, errors) = exception switch
        {
            StemVisualValidationException visual => (422, visual.Message, visual.Code, (IDictionary<string, string[]>?)null),
            ValidationException validationException => (
                (int)HttpStatusCode.BadRequest,
                "Validation failed",
                "ValidationFailed",
                validationException.Errors),
            BadRequestException badRequestException => (
                (int)HttpStatusCode.BadRequest,
                badRequestException.Message,
                badRequestException.Code,
                (IDictionary<string, string[]>?)null),
            UnsupportedMediaTypeException unsupportedMediaTypeException => (
                (int)HttpStatusCode.UnsupportedMediaType,
                unsupportedMediaTypeException.Message,
                unsupportedMediaTypeException.Code,
                (IDictionary<string, string[]>?)null),
            PayloadTooLargeException payloadTooLargeException => (
                (int)HttpStatusCode.RequestEntityTooLarge,
                payloadTooLargeException.Message,
                payloadTooLargeException.Code,
                (IDictionary<string, string[]>?)null),
            RangeNotSatisfiableException rangeNotSatisfiableException => (
                StatusCodes.Status416RangeNotSatisfiable,
                rangeNotSatisfiableException.Message,
                rangeNotSatisfiableException.Code,
                (IDictionary<string, string[]>?)null),
            ConflictException conflictException => (
                (int)HttpStatusCode.Conflict,
                conflictException.Message,
                conflictException.Code,
                (IDictionary<string, string[]>?)null),
            TransactionConflictException transactionConflictException => (
                (int)HttpStatusCode.Conflict,
                transactionConflictException.Message,
                "ConcurrentUpdate",
                (IDictionary<string, string[]>?)null),
            UnauthorizedException unauthorizedException => (
                (int)HttpStatusCode.Unauthorized,
                unauthorizedException.Message,
                unauthorizedException.Code,
                (IDictionary<string, string[]>?)null),
            ForbiddenException forbiddenException => (
                (int)HttpStatusCode.Forbidden,
                forbiddenException.Message,
                forbiddenException.Code,
                (IDictionary<string, string[]>?)null),
            NotFoundException notFoundException => (
                (int)HttpStatusCode.NotFound,
                notFoundException.Message,
                "NotFound",
                (IDictionary<string, string[]>?)null),
            ServiceUnavailableException serviceUnavailableException => (
                (int)HttpStatusCode.ServiceUnavailable,
                serviceUnavailableException.Message,
                "ServiceUnavailable",
                (IDictionary<string, string[]>?)null),
            _ => (
                (int)HttpStatusCode.InternalServerError,
                "An unexpected error occurred.",
                "InternalServerError",
                (IDictionary<string, string[]>?)null)
        };

        context.Response.ContentType = "application/json";
        context.Response.StatusCode = statusCode;

        var payload = new
        {
            status = statusCode,
            title,
            code,
            errors,
            currentBindings = (exception as ConflictException)?.CurrentBindings,
            issues = (exception as StemVisualValidationException)?.Issues,
            traceId
        };

        await context.Response.WriteAsync(
            JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            context.RequestAborted);
    }

    private void LogRequestCompleted(
        HttpContext context,
        double elapsedMilliseconds,
        string traceId,
        Exception? exception)
    {
        var statusCode = context.Response.StatusCode;
        var outcome = GetOutcome(statusCode, exception);
        var userId = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var logArguments = new object?[]
        {
            context.Request.Method,
            context.Request.Path.Value,
            statusCode,
            elapsedMilliseconds,
            traceId,
            context.TraceIdentifier,
            userId,
            context.Request.ContentLength,
            outcome
        };

        const string message =
            "HTTP request completed: {Method} {Path} responded {StatusCode} in {ElapsedMilliseconds:F1} ms; " +
            "TraceId={TraceId}, RequestId={RequestId}, UserId={UserId}, " +
            "RequestContentLength={RequestContentLength}, Outcome={Outcome}";

        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, message, logArguments);
            return;
        }

        if (statusCode is StatusCodes.Status401Unauthorized or
            StatusCodes.Status403Forbidden or
            StatusCodes.Status409Conflict or
            StatusCodes.Status413PayloadTooLarge or
            StatusCodes.Status415UnsupportedMediaType or
            StatusCodes.Status416RangeNotSatisfiable or
            StatusCodes.Status429TooManyRequests ||
            outcome.StartsWith("ClassImage.", StringComparison.Ordinal))
        {
            logger.LogWarning(message, logArguments);
            return;
        }

        logger.LogInformation(message, logArguments);
    }

    private static string GetTraceId(HttpContext context)
    {
        var activityTraceId = Activity.Current?.TraceId;
        return activityTraceId is { } value && value != default
            ? value.ToString()
            : context.TraceIdentifier;
    }

    private static string GetOutcome(int statusCode, Exception? exception)
    {
        if (exception is BadRequestException badRequestException)
        {
            return badRequestException.Code;
        }

        if (exception is ValidationException)
        {
            return "ValidationFailed";
        }

        if (exception is ConflictException conflictException)
        {
            return conflictException.Code;
        }

        if (exception is TransactionConflictException)
        {
            return "ConcurrentUpdate";
        }

        if (exception is not null)
        {
            return exception.GetType().Name;
        }

        return statusCode switch
        {
            StatusCodes.Status401Unauthorized => "Unauthorized",
            StatusCodes.Status403Forbidden => "Forbidden",
            StatusCodes.Status400BadRequest => "BadRequest",
            StatusCodes.Status404NotFound => "NotFound",
            StatusCodes.Status409Conflict => "Conflict",
            StatusCodes.Status413PayloadTooLarge => "PayloadTooLarge",
            StatusCodes.Status415UnsupportedMediaType => "UnsupportedMediaType",
            StatusCodes.Status416RangeNotSatisfiable => "RangeNotSatisfiable",
            >= StatusCodes.Status500InternalServerError => "ServerError",
            _ => "Completed"
        };
    }
}
