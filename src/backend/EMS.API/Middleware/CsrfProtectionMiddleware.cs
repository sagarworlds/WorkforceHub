using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EMS.API.Middleware
{
    public class CsrfProtectionMiddleware
    {
        public const string AuthCookieName = "ems_token";
        public const string XsrfCookieName = "XSRF-TOKEN";
        public const string XsrfHeaderName = "X-XSRF-TOKEN";

        private static readonly string[] UnsafeMethods =
        {
            HttpMethods.Post,
            HttpMethods.Put,
            HttpMethods.Patch,
            HttpMethods.Delete
        };

        private readonly RequestDelegate _next;

        public CsrfProtectionMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var isUnsafeMethod = UnsafeMethods.Any(m =>
                string.Equals(context.Request.Method, m, StringComparison.OrdinalIgnoreCase));

            var hasBearerHeader = context.Request.Headers.Authorization
                .Any(h => !string.IsNullOrWhiteSpace(h) &&
                          h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase));

            var isCookieAuthenticated = !hasBearerHeader &&
                (context.User.Identity?.IsAuthenticated ?? false) &&
                context.Request.Cookies.ContainsKey(AuthCookieName);

            if (isUnsafeMethod && isCookieAuthenticated)
            {
                var cookieToken = context.Request.Cookies[XsrfCookieName];
                var headerToken = context.Request.Headers[XsrfHeaderName].FirstOrDefault();

                if (!TokensMatch(cookieToken, headerToken))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "application/problem+json";
                    await context.Response.WriteAsJsonAsync(new ProblemDetails
                    {
                        Status = StatusCodes.Status403Forbidden,
                        Title = "Forbidden",
                        Detail = "Missing or invalid anti-forgery CSRF token.",
                        Instance = context.Request.Path
                    });
                    return;
                }
            }

            await _next(context);
        }

        private static bool TokensMatch(string? cookieToken, string? headerToken)
        {
            if (string.IsNullOrWhiteSpace(cookieToken) || string.IsNullOrWhiteSpace(headerToken))
                return false;

            var cookieBytes = Encoding.UTF8.GetBytes(cookieToken.Trim());
            var headerBytes = Encoding.UTF8.GetBytes(headerToken.Trim());
            return cookieBytes.Length == headerBytes.Length &&
                   CryptographicOperations.FixedTimeEquals(cookieBytes, headerBytes);
        }
    }
}
