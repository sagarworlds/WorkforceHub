using System;
using System.Threading.Tasks;
using EMS.Application.Interfaces.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EMS.API.Middleware
{
    public class SecurityHeadersMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly IHostEnvironment _environment;

        public SecurityHeadersMiddleware(RequestDelegate next, IHostEnvironment environment)
        {
            _next = next;
            _environment = environment;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers["X-Content-Type-Options"] = "nosniff";
                headers["X-Frame-Options"] = "DENY";
                headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";

                var isSwagger = _environment.IsDevelopment() &&
                    context.Request.Path.StartsWithSegments("/swagger", StringComparison.OrdinalIgnoreCase);

                if (!isSwagger)
                {
                    headers["Content-Security-Policy"] =
                        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
                }

                return Task.CompletedTask;
            });

            await _next(context);

            if (context.Response.StatusCode == StatusCodes.Status403Forbidden)
            {
                var auditLogger = context.RequestServices.GetService<ISecurityAuditLogger>();
                if (auditLogger != null)
                {
                    await auditLogger.LogAsync(
                        "Authorization",
                        "AccessDenied",
                        null,
                        context.Request.Path.Value,
                        new { method = context.Request.Method, path = context.Request.Path.Value });
                }
            }
        }
    }
}
