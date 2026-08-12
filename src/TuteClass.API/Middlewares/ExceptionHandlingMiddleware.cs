using System.Net;
using System.Text.Json;
using TuteClass.Application.Common.Exceptions;

namespace TuteClass.API.Middlewares;

public sealed class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception exception)
        {
            await HandleExceptionAsync(context, exception);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        logger.LogError(exception, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);

        var (statusCode, title, errors) = exception switch
        {
            ValidationException validationException => (
                (int)HttpStatusCode.BadRequest,
                "Validation failed",
                validationException.Errors),
            BadRequestException badRequestException => (
                (int)HttpStatusCode.BadRequest,
                badRequestException.Message,
                (IDictionary<string, string[]>?)null),
            ConflictException conflictException => (
                (int)HttpStatusCode.Conflict,
                conflictException.Message,
                (IDictionary<string, string[]>?)null),
            UnauthorizedException unauthorizedException => (
                (int)HttpStatusCode.Unauthorized,
                unauthorizedException.Message,
                (IDictionary<string, string[]>?)null),
            ForbiddenException forbiddenException => (
                (int)HttpStatusCode.Forbidden,
                forbiddenException.Message,
                (IDictionary<string, string[]>?)null),
            NotFoundException notFoundException => (
                (int)HttpStatusCode.NotFound,
                notFoundException.Message,
                (IDictionary<string, string[]>?)null),
            ServiceUnavailableException serviceUnavailableException => (
                (int)HttpStatusCode.ServiceUnavailable,
                serviceUnavailableException.Message,
                (IDictionary<string, string[]>?)null),
            _ => (
                (int)HttpStatusCode.InternalServerError,
                "An unexpected error occurred.",
                (IDictionary<string, string[]>?)null)
        };

        context.Response.ContentType = "application/json";
        context.Response.StatusCode = statusCode;

        var payload = new
        {
            status = statusCode,
            title,
            errors
        };

        await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
}
