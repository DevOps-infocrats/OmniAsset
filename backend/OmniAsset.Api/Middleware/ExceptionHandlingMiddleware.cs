using System.Net;
using System.Text.Json;
using OmniAsset.Application.Common;

namespace OmniAsset.Api.Middleware;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception occurred: {Message}", ex.Message);
            await HandleExceptionAsync(context, ex);
        }
    }

    private static async Task HandleExceptionAsync(HttpContext context, Exception ex)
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
            _ => (HttpStatusCode.InternalServerError, ex.ToString(), null)
        };

        context.Response.StatusCode = (int)statusCode;

        var response = new
        {
            statusCode = (int)statusCode,
            message,
            errors,
            timestamp = DateTime.UtcNow
        };

        await context.Response.WriteAsync(JsonSerializer.Serialize(response));
    }
}
