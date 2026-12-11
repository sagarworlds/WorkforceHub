using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net.Http;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EMS.Application.Helpers;
using EMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;

namespace EMS.API.Controllers
{
    public partial class AuthController
    {
        private const string OidcStateCookieName = "ems_oidc_state";

        [AllowAnonymous]
        [HttpGet("sso/config")]
        public IActionResult GetOidcConfig()
        {
            var enabled = bool.TryParse(_configuration["Oidc:Enabled"], out var parsed) && parsed;
            var providerName = _configuration["Oidc:ProviderName"];
            return Ok(new
            {
                enabled,
                providerName = string.IsNullOrWhiteSpace(providerName) ? "Enterprise SSO" : providerName
            });
        }

        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [HttpGet("sso/login")]
        public async Task<IActionResult> OidcLogin(
            [FromQuery] string? organizationSlug = null,
            CancellationToken cancellationToken = default)
        {
            if (!(bool.TryParse(_configuration["Oidc:Enabled"], out var enabled) && enabled))
                return NotFound(new { message = "Enterprise SSO is not enabled." });

            var org = await ResolveOrganizationAsync(organizationSlug);
            if (org == null)
                return Redirect(BuildFrontendErrorUrl("Organization was not found or is inactive."));

            var metadata = await ResolveOidcEndpointsAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(metadata.AuthorizationEndpoint) || string.IsNullOrWhiteSpace(metadata.ClientId))
                return Redirect(BuildFrontendErrorUrl("OIDC provider configuration is incomplete."));

            var state = InviteCodeHelper.GenerateCode(24);
            var nonce = InviteCodeHelper.GenerateCode(24);
            var codeVerifier = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            var codeChallenge = Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

            var statePayload = JsonSerializer.Serialize(new OidcStatePayload(
                state,
                codeVerifier,
                nonce,
                org.Id,
                DateTime.UtcNow.AddMinutes(5)));

            Response.Cookies.Append(
                OidcStateCookieName,
                _secretProtector.Protect(statePayload),
                new CookieOptions
                {
                    HttpOnly = true,
                    Secure = Request.IsHttps,
                    SameSite = SameSiteMode.Lax,
                    Path = "/api/Auth/sso",
                    Expires = DateTimeOffset.UtcNow.AddMinutes(5)
                });

            var redirectUri = ResolveOidcRedirectUri();
            var scopes = string.IsNullOrWhiteSpace(_configuration["Oidc:Scopes"])
                ? "openid profile email"
                : _configuration["Oidc:Scopes"]!;

            var authUrl =
                $"{metadata.AuthorizationEndpoint}" +
                $"?response_type=code" +
                $"&client_id={Uri.EscapeDataString(metadata.ClientId)}" +
                $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                $"&scope={Uri.EscapeDataString(scopes)}" +
                $"&state={Uri.EscapeDataString(state)}" +
                $"&nonce={Uri.EscapeDataString(nonce)}" +
                $"&code_challenge={Uri.EscapeDataString(codeChallenge)}" +
                $"&code_challenge_method=S256";

            return Redirect(authUrl);
        }

        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [HttpGet("sso/callback")]
        public async Task<IActionResult> OidcCallback(
            [FromQuery] string? code = null,
            [FromQuery] string? state = null,
            [FromQuery] string? error = null,
            CancellationToken cancellationToken = default)
        {
            var protectedCookie = Request.Cookies.TryGetValue(OidcStateCookieName, out var rawCookie) ? rawCookie : null;
            Response.Cookies.Delete(OidcStateCookieName, new CookieOptions
            {
                Path = "/api/Auth/sso",
                Secure = Request.IsHttps,
                SameSite = SameSiteMode.Lax
            });

            if (!(bool.TryParse(_configuration["Oidc:Enabled"], out var enabled) && enabled))
                return NotFound(new { message = "Enterprise SSO is not enabled." });

            if (!string.IsNullOrWhiteSpace(error))
                return Redirect(BuildFrontendErrorUrl($"SSO login failed: {error}"));

            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state) || string.IsNullOrWhiteSpace(protectedCookie))
                return Redirect(BuildFrontendErrorUrl("Missing SSO authorization code or state."));

            OidcStatePayload? statePayload;
            try
            {
                var json = _secretProtector.Unprotect(protectedCookie);
                statePayload = JsonSerializer.Deserialize<OidcStatePayload>(json);
            }
            catch
            {
                return Redirect(BuildFrontendErrorUrl("Invalid SSO state cookie."));
            }

            if (statePayload == null ||
                statePayload.ExpiresAtUtc <= DateTime.UtcNow ||
                !CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(statePayload.State),
                    Encoding.UTF8.GetBytes(state)))
            {
                return Redirect(BuildFrontendErrorUrl("SSO state expired or failed CSRF verification."));
            }

            var metadata = await ResolveOidcEndpointsAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(metadata.TokenEndpoint) ||
                string.IsNullOrWhiteSpace(metadata.JwksUri) ||
                string.IsNullOrWhiteSpace(metadata.ClientId))
            {
                return Redirect(BuildFrontendErrorUrl("OIDC provider endpoints are misconfigured."));
            }

            var client = _httpClientFactory?.CreateClient("Oidc") ?? new HttpClient();
            var form = new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = ResolveOidcRedirectUri(),
                ["client_id"] = metadata.ClientId,
                ["code_verifier"] = statePayload.CodeVerifier
            };
            if (!string.IsNullOrWhiteSpace(metadata.ClientSecret))
            {
                form["client_secret"] = metadata.ClientSecret;
            }

            using var tokenResp = await client.PostAsync(metadata.TokenEndpoint, new FormUrlEncodedContent(form), cancellationToken);
            if (!tokenResp.IsSuccessStatusCode)
                return Redirect(BuildFrontendErrorUrl("Failed to exchange SSO authorization code."));

            using var tokenDoc = JsonDocument.Parse(await tokenResp.Content.ReadAsStringAsync(cancellationToken));
            if (!tokenDoc.RootElement.TryGetProperty("id_token", out var idTokenElem) ||
                string.IsNullOrWhiteSpace(idTokenElem.GetString()))
            {
                return Redirect(BuildFrontendErrorUrl("OIDC provider did not return an id_token."));
            }

            var idToken = idTokenElem.GetString()!;
            ClaimsPrincipal principal;
            try
            {
                var jwksJson = await client.GetStringAsync(metadata.JwksUri, cancellationToken);
                var jwks = new JsonWebKeySet(jwksJson);
                var handler = new JwtSecurityTokenHandler();
                var validationParams = new TokenValidationParameters
                {
                    ValidateIssuer = !string.IsNullOrWhiteSpace(metadata.Issuer),
                    ValidIssuer = metadata.Issuer,
                    ValidateAudience = true,
                    ValidAudience = metadata.ClientId,
                    ValidateLifetime = true,
                    IssuerSigningKeys = jwks.GetSigningKeys(),
                    ClockSkew = TimeSpan.FromMinutes(2)
                };

                principal = handler.ValidateToken(idToken, validationParams, out _);
            }
            catch
            {
                return Redirect(BuildFrontendErrorUrl("OIDC id_token signature or claims verification failed."));
            }

            var tokenNonce = principal.FindFirstValue("nonce");
            if (!string.Equals(tokenNonce, statePayload.Nonce, StringComparison.Ordinal))
                return Redirect(BuildFrontendErrorUrl("OIDC nonce mismatch."));

            var email = principal.FindFirstValue(ClaimTypes.Email)
                ?? principal.FindFirstValue("email")
                ?? principal.FindFirstValue("preferred_username");
            if (string.IsNullOrWhiteSpace(email))
                return Redirect(BuildFrontendErrorUrl("OIDC token did not provide a user email address."));

            var normalizedEmail = email.Trim().ToLowerInvariant();
            var user = (await _userRepository.QueryUnscopedAsync(q =>
                q.Where(u => u.OrganizationId == statePayload.OrganizationId && u.Email.ToLower() == normalizedEmail)))
                .FirstOrDefault();

            if (user == null)
            {
                var autoProvision = bool.TryParse(_configuration["Oidc:AutoProvisionUsers"], out var ap) && ap;
                var matchingEmp = (await _employeeRepository.QueryUnscopedAsync(q =>
                    q.Where(e => e.OrganizationId == statePayload.OrganizationId && e.Email.ToLower() == normalizedEmail)))
                    .FirstOrDefault();

                if (!autoProvision && matchingEmp == null)
                    return Redirect(BuildFrontendErrorUrl("No active account or employee profile matched your SSO email."));

                var employeeRole = (await _roleRepository.FindAsync(r => r.Name == "Employee")).FirstOrDefault()
                    ?? throw new InvalidOperationException("Default 'Employee' role missing.");

                var displayName = principal.FindFirstValue("name") ?? matchingEmp?.FirstName ?? email.Split('@')[0];
                var baseUserName = new string(email.Split('@')[0].Where(c => char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-').ToArray());
                if (baseUserName.Length < 3) baseUserName = $"sso_{InviteCodeHelper.GenerateCode(3).ToLowerInvariant()}";

                user = await CreateUserInternalAsync(
                    baseUserName,
                    email.Trim(),
                    $"{InviteCodeHelper.GenerateCode(12)}#A1a",
                    displayName,
                    employeeRole.Id,
                    statePayload.OrganizationId,
                    isAdminCreated: true);
            }

            if (!user.IsActive)
                return Redirect(BuildFrontendErrorUrl("Your WorkforceHub account is deactivated."));

            var role = await _roleRepository.GetByIdAsync(user.RoleId ?? Guid.Empty);
            if (role == null)
                return Redirect(BuildFrontendErrorUrl("Account has no assigned role."));

            if (user.TwoFactorEnabled && !string.IsNullOrWhiteSpace(user.TotpSecret))
            {
                var mfaToken = InviteCodeHelper.GenerateCode(24);
                user.MfaChallengeTokenHash = InviteCodeHelper.HashCode(mfaToken);
                user.MfaChallengeExpiresAt = DateTime.UtcNow.Add(MfaChallengeLifetime);
                _userRepository.Update(user);
                await _userRepository.SaveChangesAsync();

                var frontendBaseMfa = GetFrontendBaseUrl();
                return Redirect($"{frontendBaseMfa}/login?mfaChallenge={Uri.EscapeDataString(mfaToken)}");
            }

            await IssueSessionResponseAsync(user, role, useCookie: true);
            await _securityAuditLogger.LogAsync(
                "Authentication",
                "OidcLoginSuccess",
                user.Id,
                user.Id.ToString(),
                new { email = user.Email },
                organizationId: user.OrganizationId);

            return Redirect($"{GetFrontendBaseUrl()}/dashboard");
        }

        private string ResolveOidcRedirectUri()
        {
            var configured = _configuration["Oidc:RedirectUri"];
            if (!string.IsNullOrWhiteSpace(configured))
                return configured;

            return $"{Request.Scheme}://{Request.Host}/api/Auth/sso/callback";
        }

        private string GetFrontendBaseUrl()
        {
            var baseUrl = _configuration["Email:FrontendBaseUrl"]?.TrimEnd('/');
            if (!string.IsNullOrWhiteSpace(baseUrl))
                return baseUrl;

            return $"{Request.Scheme}://{Request.Host}";
        }

        private string BuildFrontendErrorUrl(string message) =>
            $"{GetFrontendBaseUrl()}/login?ssoError={Uri.EscapeDataString(message)}";

        private async Task<OidcEndpoints> ResolveOidcEndpointsAsync(CancellationToken cancellationToken)
        {
            var authority = _configuration["Oidc:Authority"]?.TrimEnd('/');
            var authEndpoint = _configuration["Oidc:AuthorizationEndpoint"];
            var tokenEndpoint = _configuration["Oidc:TokenEndpoint"];
            var jwksUri = _configuration["Oidc:JwksUri"];
            var clientId = _configuration["Oidc:ClientId"];
            var clientSecret = _configuration["Oidc:ClientSecret"];

            if ((string.IsNullOrWhiteSpace(authEndpoint) ||
                 string.IsNullOrWhiteSpace(tokenEndpoint) ||
                 string.IsNullOrWhiteSpace(jwksUri)) &&
                !string.IsNullOrWhiteSpace(authority))
            {
                try
                {
                    var client = _httpClientFactory?.CreateClient("Oidc") ?? new HttpClient();
                    var discoveryJson = await client.GetStringAsync($"{authority}/.well-known/openid-configuration", cancellationToken);
                    using var doc = JsonDocument.Parse(discoveryJson);
                    if (string.IsNullOrWhiteSpace(authEndpoint) && doc.RootElement.TryGetProperty("authorization_endpoint", out var a))
                        authEndpoint = a.GetString();
                    if (string.IsNullOrWhiteSpace(tokenEndpoint) && doc.RootElement.TryGetProperty("token_endpoint", out var t))
                        tokenEndpoint = t.GetString();
                    if (string.IsNullOrWhiteSpace(jwksUri) && doc.RootElement.TryGetProperty("jwks_uri", out var j))
                        jwksUri = j.GetString();
                }
                catch
                {
                    // Handled cleanly by caller checking null endpoints
                }
            }

            return new OidcEndpoints(authority, authEndpoint, tokenEndpoint, jwksUri, clientId, clientSecret);
        }

        private static string Base64UrlEncode(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private sealed record OidcStatePayload(
            string State,
            string CodeVerifier,
            string Nonce,
            Guid OrganizationId,
            DateTime ExpiresAtUtc);

        private sealed record OidcEndpoints(
            string? Issuer,
            string? AuthorizationEndpoint,
            string? TokenEndpoint,
            string? JwksUri,
            string? ClientId,
            string? ClientSecret);
    }
}
