using System.Diagnostics;
using System.Net;
using System.Text.Json;
using OmniAsset.Application.Common;

namespace OmniAsset.Api.Middleware;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly IHostEnvironment _env;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger, IHostEnvironment env)
    {
        _next = next;
        _logger = logger;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? context.TraceIdentifier;
            if (ex is NotFoundException or UnauthorizedException or TenantIsolationException or ConflictException or ValidationException)
            {
                _logger.LogWarning("Handled domain exception ({Type}, CorrelationId: {CorrelationId}): {Message}", ex.GetType().Name, correlationId, ex.Message);
            }
            else
            {
                _logger.LogError(ex, "Unhandled exception occurred (CorrelationId: {CorrelationId}): {Message}", correlationId, ex.Message);
            }
            await HandleExceptionAsync(context, ex, correlationId, _env.IsDevelopment());
        }
    }

    private static async Task HandleExceptionAsync(HttpContext context, Exception ex, string correlationId, bool isDevelopment)
    {
        context.Response.ContentType = "application/json";

        var (statusCode, message, errors) = ex switch
        {
            NotFoundException notFound => (HttpStatusCode.NotFound, notFound.Message, null),
            UnauthorizedException unauth => (HttpStatusCode.Unauthorized, unauth.Message, null),
            TenantIsolationException isolation => (HttpStatusCode.Forbidden, isolation.Message, null),
            EmailDeliveryException email => (HttpStatusCode.BadGateway, email.Message, null),
            ConflictException conflict => (HttpStatusCode.Conflict, conflict.Message, null),
            ValidationException val => (HttpStatusCode.BadRequest, val.Message, val.Errors),
            _ => (HttpStatusCode.InternalServerError,
                isDevelopment ? ex.ToString() : $"An unexpected error occurred. Reference ID: {correlationId}",
                null)
        };

        context.Response.StatusCode = (int)statusCode;

        var response = new
        {
            statusCode = (int)statusCode,
            message,
            errors,
            correlationId,
            timestamp = DateTime.UtcNow
        };

        await context.Response.WriteAsync(JsonSerializer.Serialize(response));
    }
}
