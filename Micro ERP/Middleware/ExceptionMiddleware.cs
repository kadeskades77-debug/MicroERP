using System.Text.Json;
using MicroERP.Application.Common.Exceptions;

namespace MicroERP.API.Middlewares
{
    public class ExceptionMiddleware
    {
        private const string GenericErrorMessage =
            "An unexpected error occurred. Please try again later.";

        private readonly RequestDelegate _next;
        private readonly ILogger<ExceptionMiddleware> _logger;

        public ExceptionMiddleware(
            RequestDelegate next,
            ILogger<ExceptionMiddleware> logger)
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
            catch (NotFoundException ex)
            {
                _logger.LogWarning(
                    ex,
                    "NotFoundException handled for {Method} {Path}",
                    context.Request.Method,
                    context.Request.Path);

                await WriteErrorResponseAsync(context, 404, ex.Message);
            }
            catch (ValidationException ex)
            {
                _logger.LogWarning(
                    ex,
                    "ValidationException handled for {Method} {Path}",
                    context.Request.Method,
                    context.Request.Path);

                await WriteErrorResponseAsync(context, 400, ex.Message);
            }
            catch (BusinessException ex)
            {
                _logger.LogWarning(
                    ex,
                    "BusinessException handled for {Method} {Path}",
                    context.Request.Method,
                    context.Request.Path);

                await WriteErrorResponseAsync(context, 400, ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Unhandled exception for {Method} {Path}",
                    context.Request.Method,
                    context.Request.Path);

                await WriteErrorResponseAsync(context, 500, GenericErrorMessage);
            }
        }

        private static async Task WriteErrorResponseAsync(
            HttpContext context,
            int statusCode,
            string message)
        {
            if (context.Response.HasStarted)
                return;

            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/json";

            await context.Response.WriteAsync(
                JsonSerializer.Serialize(
                    new { message }));
        }
    }
}
