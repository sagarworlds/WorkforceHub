using System;
using System.Net;
using System.Threading.Tasks;
using EMS.Application.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EMS.API.Middleware
{
    public class ExceptionHandlingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<ExceptionHandlingMiddleware> _logger;
        private readonly IHostEnvironment _environment;

        public ExceptionHandlingMiddleware(
            RequestDelegate next,
            ILogger<ExceptionHandlingMiddleware> logger,
            IHostEnvironment environment)
        {
            _next = next;
            _logger = logger;
            _environment = environment;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                await HandleExceptionAsync(context, ex);
            }
        }

        private async Task HandleExceptionAsync(HttpContext context, Exception exception)
        {
            var (statusCode, title, detail) = exception switch
            {
                NotFoundException => (HttpStatusCode.NotFound, "Resource not found", exception.Message),
                ConflictException => (HttpStatusCode.Conflict, "Conflict", exception.Message),
                BusinessRuleException => (HttpStatusCode.BadRequest, "Invalid request", exception.Message),
                ForbiddenAccessException => (HttpStatusCode.Forbidden, "Forbidden", exception.Message),
                _ => (
                    HttpStatusCode.InternalServerError,
                    "An unexpected error occurred",
                    _environment.IsDevelopment() ? exception.Message : "Please contact support if the problem persists."
                )
            };

            if (statusCode == HttpStatusCode.InternalServerError)
            {
                _logger.LogError(exception, "Unhandled exception while processing {Method} {Path}", context.Request.Method, context.Request.Path);
            }
            else
            {
                _logger.LogWarning("Handled {ExceptionType} ({StatusCode}): {Message}", exception.GetType().Name, (int)statusCode, exception.Message);
            }

            var problem = new ProblemDetails
            {
                Status = (int)statusCode,
                Title = title,
                Detail = detail,
                Instance = context.Request.Path
            };

            context.Response.StatusCode = (int)statusCode;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(problem);
        }
    }
}
