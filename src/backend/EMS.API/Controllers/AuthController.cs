using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using EMS.API.Middleware;
using EMS.Application.DTOs;
using EMS.Application.Exceptions;
using EMS.Application.Helpers;
using EMS.Application.Interfaces;
using EMS.Application.Interfaces.Services;
using EMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;

namespace EMS.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public partial class AuthController : ControllerBase
    {
        private const int MaxFailedLoginAttempts = 5;
        private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(7);
        private static readonly TimeSpan PasswordResetLifetime = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan MfaChallengeLifetime = TimeSpan.FromMinutes(5);

        private readonly IGenericRepository<ApplicationUser> _userRepository;
        private readonly IGenericRepository<ApplicationRole> _roleRepository;
        private readonly IGenericRepository<Employee> _employeeRepository;
        private readonly IGenericRepository<RefreshToken> _refreshTokenRepository;
        private readonly IGenericRepository<Organization> _organizationRepository;
        private readonly ITokenService _tokenService;
        private readonly IPasswordHasher _passwordHasher;
        private readonly ISecretProtector _secretProtector;
        private readonly ICurrentUserService _currentUser;
        private readonly ISecurityAuditLogger _securityAuditLogger;
        private readonly IEmailSender _emailSender;
        private readonly IConfiguration _configuration;
        private readonly IHttpClientFactory? _httpClientFactory;

        public AuthController(
            IGenericRepository<ApplicationUser> userRepository,
            IGenericRepository<ApplicationRole> roleRepository,
            IGenericRepository<Employee> employeeRepository,
            IGenericRepository<RefreshToken> refreshTokenRepository,
            IGenericRepository<Organization> organizationRepository,
            ITokenService tokenService,
            IPasswordHasher passwordHasher,
            ISecretProtector secretProtector,
            ICurrentUserService currentUser,
            ISecurityAuditLogger securityAuditLogger,
            IEmailSender emailSender,
            IConfiguration configuration,
            IHttpClientFactory? httpClientFactory = null)
        {
            _userRepository = userRepository;
            _roleRepository = roleRepository;
            _employeeRepository = employeeRepository;
            _refreshTokenRepository = refreshTokenRepository;
            _organizationRepository = organizationRepository;
            _tokenService = tokenService;
            _passwordHasher = passwordHasher;
            _secretProtector = secretProtector;
            _currentUser = currentUser;
            _securityAuditLogger = securityAuditLogger;
            _emailSender = emailSender;
            _configuration = configuration;
            _httpClientFactory = httpClientFactory;
        }

        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [HttpPost("login")]
        public async Task<ActionResult<AuthResponseDto>> Login(
            [FromBody] LoginDto loginDto,
            [FromQuery] bool useCookie = false)
        {
            var normalizedUsername = loginDto.Username.Trim().ToLowerInvariant();
            var user = await ResolveUserForUnscopedAuthAsync(normalizedUsername, byEmail: false, loginDto.OrganizationSlug);

            if (user != null && user.LockoutEndUtc.HasValue && user.LockoutEndUtc.Value > DateTime.UtcNow)
            {
                await _securityAuditLogger.LogAsync(
                    "Authentication",
                    "LoginBlockedLocked",
                    user.Id,
                    user.Id.ToString(),
                    new { userName = user.UserName },
                    organizationId: user.OrganizationId);

                return Unauthorized(new ProblemDetails
                {
                    Status = 401,
                    Title = "Authentication failed",
                    Detail = "Invalid username or password, or account temporarily locked."
                });
            }

            if (user == null || !_passwordHasher.VerifyPassword(loginDto.Password, user.PasswordHash))
            {
                if (user != null)
                {
                    // Reset failed attempt counter once a previous lockout window has expired
                    if (user.LockoutEndUtc.HasValue && user.LockoutEndUtc.Value <= DateTime.UtcNow)
                    {
                        user.FailedLoginCount = 0;
                        user.LockoutEndUtc = null;
                    }

                    user.FailedLoginCount++;
                    var lockedNow = user.FailedLoginCount >= MaxFailedLoginAttempts;
                    if (lockedNow)
                    {
                        user.LockoutEndUtc = DateTime.UtcNow.Add(LockoutDuration);
                        user.TokenVersion++;
                    }

                    _userRepository.Update(user);
                    await _userRepository.SaveChangesAsync();

                    if (lockedNow)
                    {
                        await RevokeUserRefreshTokensAsync(user.Id);
                    }

                    await _securityAuditLogger.LogAsync(
                        "Authentication",
                        lockedNow ? "AccountLocked" : "LoginFailed",
                        user.Id,
                        user.Id.ToString(),
                        new { userName = user.UserName, failedAttempts = user.FailedLoginCount },
                        organizationId: user.OrganizationId);
                }
                else
                {
                    await _securityAuditLogger.LogAsync(
                        "Authentication",
                        "LoginFailed",
                        null,
                        normalizedUsername,
                        new { userName = normalizedUsername });
                }

                return Unauthorized(new ProblemDetails
                {
                    Status = 401,
                    Title = "Authentication failed",
                    Detail = "Invalid username or password, or account temporarily locked."
                });
            }

            if (!user.IsActive)
            {
                await _securityAuditLogger.LogAsync(
                    "Authentication",
                    "LoginBlockedInactive",
                    user.Id,
                    user.Id.ToString(),
                    new { userName = user.UserName },
                    organizationId: user.OrganizationId);

                return StatusCode(403, new ProblemDetails
                {
                    Status = 403,
                    Title = "Account disabled",
                    Detail = "Your user account is inactive."
                });
            }

            if (user.FailedLoginCount != 0 || user.LockoutEndUtc.HasValue)
            {
                user.FailedLoginCount = 0;
                user.LockoutEndUtc = null;
                _userRepository.Update(user);
                await _userRepository.SaveChangesAsync();
            }

            var role = await _roleRepository.GetByIdAsync(user.RoleId ?? Guid.Empty);
            if (role == null)
            {
                return Unauthorized(new ProblemDetails
                {
                    Status = 401,
                    Title = "Invalid account configuration",
                    Detail = "User has no assigned role."
                });
            }

            if (user.TwoFactorEnabled && !string.IsNullOrWhiteSpace(user.TotpSecret))
            {
                var challengeToken = InviteCodeHelper.GenerateCode(24);
                user.MfaChallengeTokenHash = InviteCodeHelper.HashCode(challengeToken);
                user.MfaChallengeExpiresAt = DateTime.UtcNow.Add(MfaChallengeLifetime);
                _userRepository.Update(user);
                await _userRepository.SaveChangesAsync();

                await _securityAuditLogger.LogAsync(
                    "Authentication",
                    "MfaChallengeIssued",
                    user.Id,
                    user.Id.ToString(),
                    organizationId: user.OrganizationId);

                return Ok(new AuthResponseDto
                {
                    RequiresTwoFactor = true,
                    TwoFactorChallengeToken = challengeToken,
                    UserId = user.Id,
                    UserName = user.UserName,
                    Role = role.Name,
                    MustChangePassword = user.MustChangePassword
                });
            }

            var response = await IssueSessionResponseAsync(user, role, useCookie);
            await _securityAuditLogger.LogAsync(
                "Authentication",
                "LoginSuccess",
                user.Id,
                user.Id.ToString(),
                new { userName = user.UserName, role = role.Name, cookieMode = useCookie },
                organizationId: user.OrganizationId);

            return Ok(response);
        }

        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [HttpPost("verify-2fa")]
        public async Task<ActionResult<AuthResponseDto>> VerifyTwoFactor(
            [FromBody] VerifyTwoFactorDto dto,
            [FromQuery] bool useCookie = false)
        {
            var challengeHash = InviteCodeHelper.HashCode(dto.ChallengeToken);
            var user = (await _userRepository.QueryUnscopedAsync(q =>
                q.Where(u => u.MfaChallengeTokenHash == challengeHash)))
                .FirstOrDefault();

            if (user == null ||
                !InviteCodeHelper.VerifyCode(dto.ChallengeToken, user.MfaChallengeTokenHash, user.MfaChallengeExpiresAt) ||
                !user.TwoFactorEnabled ||
                string.IsNullOrWhiteSpace(user.TotpSecret))
            {
                return Unauthorized(new ProblemDetails
                {
                    Status = 401,
                    Title = "MFA verification failed",
                    Detail = "Invalid or expired two-factor challenge."
                });
            }

            if (user.LockoutEndUtc.HasValue && user.LockoutEndUtc.Value > DateTime.UtcNow)
            {
                return Unauthorized(new ProblemDetails
                {
                    Status = 401,
                    Title = "Account locked",
                    Detail = "Account is temporarily locked due to repeated failed attempts."
                });
            }

            if (!user.IsActive)
            {
                return StatusCode(403, new ProblemDetails
                {
                    Status = 403,
                    Title = "Account disabled",
                    Detail = "Your user account is inactive."
                });
            }

            var secret = _secretProtector.Unprotect(user.TotpSecret);
            var verified = false;
            var usedRecovery = false;

            if (dto.IsRecoveryCode)
            {
                if (TotpHelper.TryConsumeRecoveryCode(dto.Code, user.RecoveryCodesHashesJson, out var updatedHashes))
                {
                    user.RecoveryCodesHashesJson = updatedHashes;
                    verified = true;
                    usedRecovery = true;
                }
            }
            else
            {
                verified = TotpHelper.VerifyCode(secret, dto.Code);
            }

            if (!verified)
            {
                user.FailedLoginCount++;
                var lockedNow = user.FailedLoginCount >= MaxFailedLoginAttempts;
                if (lockedNow)
                {
                    user.LockoutEndUtc = DateTime.UtcNow.Add(LockoutDuration);
                    user.MfaChallengeTokenHash = null;
                    user.MfaChallengeExpiresAt = null;
                    user.TokenVersion++;
                }

                _userRepository.Update(user);
                await _userRepository.SaveChangesAsync();

                if (lockedNow)
                {
                    await RevokeUserRefreshTokensAsync(user.Id);
                }

                await _securityAuditLogger.LogAsync(
                    "Authentication",
                    lockedNow ? "AccountLocked" : "TwoFactorFailed",
                    user.Id,
                    user.Id.ToString(),
                    organizationId: user.OrganizationId);

                return Unauthorized(new ProblemDetails
                {
                    Status = 401,
                    Title = "MFA verification failed",
                    Detail = "Invalid authenticator or recovery code."
                });
            }

            user.MfaChallengeTokenHash = null;
            user.MfaChallengeExpiresAt = null;
            user.FailedLoginCount = 0;
            user.LockoutEndUtc = null;
            _userRepository.Update(user);
            await _userRepository.SaveChangesAsync();

            var role = await _roleRepository.GetByIdAsync(user.RoleId ?? Guid.Empty);
            if (role == null)
            {
                return Unauthorized(new ProblemDetails
                {
                    Status = 401,
                    Title = "Invalid account configuration",
                    Detail = "User has no assigned role."
                });
            }

            var response = await IssueSessionResponseAsync(user, role, useCookie);
            await _securityAuditLogger.LogAsync(
                "Authentication",
                "LoginSuccessMfa",
                user.Id,
                user.Id.ToString(),
                new { usedRecovery, cookieMode = useCookie },
                organizationId: user.OrganizationId);

            return Ok(response);
        }

        [Authorize]
        [HttpGet("2fa/status")]
        public async Task<ActionResult<TwoFactorStatusDto>> GetTwoFactorStatus()
        {
            if (!_currentUser.UserId.HasValue)
                return Unauthorized();

            var user = await _userRepository.GetByIdAsync(_currentUser.UserId.Value);
            if (user == null)
                return NotFound();

            return Ok(new TwoFactorStatusDto
            {
                Enabled = user.TwoFactorEnabled,
                RemainingRecoveryCodes = TotpHelper.CountRemainingRecoveryCodes(user.RecoveryCodesHashesJson)
            });
        }

        [Authorize]
        [HttpPost("2fa/setup")]
        public async Task<ActionResult<TwoFactorSetupDto>> SetupTwoFactor()
        {
            if (!_currentUser.UserId.HasValue)
                return Unauthorized();

            var user = await _userRepository.GetByIdAsync(_currentUser.UserId.Value);
            if (user == null)
                return NotFound();

            var secret = TotpHelper.GenerateSecret();
            user.PendingTotpSecret = _secretProtector.Protect(secret);
            _userRepository.Update(user);
            await _userRepository.SaveChangesAsync();

            const string issuer = "WorkforceHub";
            return Ok(new TwoFactorSetupDto
            {
                Secret = secret,
                OtpAuthUri = TotpHelper.BuildOtpAuthUri(issuer, user.Email, secret),
                Issuer = issuer,
                Account = user.Email
            });
        }

        [Authorize]
        [EnableRateLimiting("auth")]
        [HttpPost("2fa/enable")]
        public async Task<ActionResult<object>> EnableTwoFactor([FromBody] EnableTwoFactorDto dto)
        {
            if (!_currentUser.UserId.HasValue)
                return Unauthorized();

            var user = await _userRepository.GetByIdAsync(_currentUser.UserId.Value);
            if (user == null)
                return NotFound();

            if (string.IsNullOrWhiteSpace(user.PendingTotpSecret))
                throw new BusinessRuleException("Please start two-factor setup before verifying.");

            var pendingSecret = _secretProtector.Unprotect(user.PendingTotpSecret);
            if (!TotpHelper.VerifyCode(pendingSecret, dto.Code))
                throw new BusinessRuleException("Invalid 6-digit verification code.");

            var (plainCodes, hashedJson) = TotpHelper.GenerateRecoveryCodes();
            user.TotpSecret = user.PendingTotpSecret;
            user.PendingTotpSecret = null;
            user.TwoFactorEnabled = true;
            user.RecoveryCodesHashesJson = hashedJson;
            _userRepository.Update(user);
            await _userRepository.SaveChangesAsync();

            await _securityAuditLogger.LogAsync(
                "Authentication",
                "TwoFactorEnabled",
                user.Id,
                user.Id.ToString());

            return Ok(new
            {
                message = "Two-factor authentication enabled successfully.",
                recoveryCodes = plainCodes
            });
        }

        [Authorize]
        [EnableRateLimiting("auth")]
        [HttpPost("2fa/disable")]
        public async Task<IActionResult> DisableTwoFactor([FromBody] DisableTwoFactorDto dto)
        {
            if (!_currentUser.UserId.HasValue)
                return Unauthorized();

            var user = await _userRepository.GetByIdAsync(_currentUser.UserId.Value);
            if (user == null)
                return NotFound();

            VerifyPasswordAndTwoFactorOrThrow(user, dto.CurrentPassword, dto.Code);

            ClearTwoFactorState(user);
            _userRepository.Update(user);
            await _userRepository.SaveChangesAsync();

            await _securityAuditLogger.LogAsync(
                "Authentication",
                "TwoFactorDisabled",
                user.Id,
                user.Id.ToString());

            return Ok(new { message = "Two-factor authentication has been disabled." });
        }

        [Authorize]
        [EnableRateLimiting("auth")]
        [HttpPost("2fa/recovery-codes/regenerate")]
        public async Task<ActionResult<object>> RegenerateRecoveryCodes([FromBody] DisableTwoFactorDto dto)
        {
            if (!_currentUser.UserId.HasValue)
                return Unauthorized();

            var user = await _userRepository.GetByIdAsync(_currentUser.UserId.Value);
            if (user == null)
                return NotFound();

            VerifyPasswordAndTwoFactorOrThrow(user, dto.CurrentPassword, dto.Code);

            var (plainCodes, hashedJson) = TotpHelper.GenerateRecoveryCodes();
            user.RecoveryCodesHashesJson = hashedJson;
            _userRepository.Update(user);
            await _userRepository.SaveChangesAsync();

            await _securityAuditLogger.LogAsync(
                "Authentication",
                "TwoFactorRecoveryCodesRegenerated",
                user.Id,
                user.Id.ToString());

            return Ok(new
            {
                message = "Backup recovery codes regenerated.",
                recoveryCodes = plainCodes
            });
        }

        private void VerifyPasswordAndTwoFactorOrThrow(ApplicationUser user, string currentPassword, string code)
        {
            if (!user.TwoFactorEnabled || string.IsNullOrWhiteSpace(user.TotpSecret))
                throw new BusinessRuleException("Two-factor authentication is not currently enabled.");

            if (!_passwordHasher.VerifyPassword(currentPassword, user.PasswordHash))
                throw new BusinessRuleException("Current password is incorrect.");

            var secret = _secretProtector.Unprotect(user.TotpSecret);
            var validCode = TotpHelper.VerifyCode(secret, code) ||
                TotpHelper.TryConsumeRecoveryCode(code, user.RecoveryCodesHashesJson, out _);
            if (!validCode)
                throw new BusinessRuleException("Invalid authenticator or recovery code.");
        }

        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [HttpPost("refresh")]
        public async Task<ActionResult<AuthResponseDto>> Refresh(
            [FromBody] RefreshTokenRequestDto? dto = null,
            [FromQuery] bool useCookie = false)
        {
            var hasCookie = Request.Cookies.TryGetValue(CsrfProtectionMiddleware.RefreshCookieName, out var cookieRefreshToken) &&
                !string.IsNullOrWhiteSpace(cookieRefreshToken);

            var rawToken = hasCookie ? cookieRefreshToken : dto?.RefreshToken;
            if (string.IsNullOrWhiteSpace(rawToken))
            {
                return Unauthorized(new ProblemDetails
                {
                    Status = 401,
                    Title = "Invalid refresh token",
                    Detail = "Refresh token is missing."
                });
            }

            var tokenHash = InviteCodeHelper.HashCode(rawToken);
            var stored = (await _refreshTokenRepository.QueryUnscopedAsync(q =>
                q.Where(t => t.TokenHash == tokenHash)))
                .FirstOrDefault();
            if (stored == null)
            {
                if (hasCookie) ClearAuthCookies();
                return Unauthorized(new ProblemDetails
                {
                    Status = 401,
                    Title = "Invalid refresh token",
                    Detail = "Refresh token is invalid."
                });
            }

            if (stored.RevokedAt.HasValue)
            {
                // Reuse of an already rotated/revoked token triggers full session revocation
                await RevokeUserRefreshTokensAsync(stored.UserId);
                var compromisedUser = (await _userRepository.QueryUnscopedAsync(q =>
                    q.Where(u => u.Id == stored.UserId)))
                    .FirstOrDefault();
                if (compromisedUser != null)
                {
                    compromisedUser.TokenVersion++;
                    _userRepository.Update(compromisedUser);
                    await _userRepository.SaveChangesAsync();
                }

                await _securityAuditLogger.LogAsync(
                    "Authentication",
                    "RefreshTokenReuseDetected",
                    stored.UserId,
                    stored.UserId.ToString(),
                    organizationId: stored.OrganizationId);

                if (hasCookie) ClearAuthCookies();
                return Unauthorized(new ProblemDetails
                {
                    Status = 401,
                    Title = "Session revoked",
                    Detail = "Refresh token reuse detected. Please sign in again."
                });
            }

            if (stored.ExpiresAt <= DateTime.UtcNow)
            {
                if (hasCookie) ClearAuthCookies();
                return Unauthorized(new ProblemDetails
                {
                    Status = 401,
                    Title = "Refresh token expired",
                    Detail = "Refresh token has expired. Please sign in again."
                });
            }

            var user = (await _userRepository.QueryUnscopedAsync(q =>
                q.Where(u => u.Id == stored.UserId)))
                .FirstOrDefault();
            if (user == null || !user.IsActive)
            {
                if (hasCookie) ClearAuthCookies();
                return Unauthorized(new ProblemDetails
                {
                    Status = 401,
                    Title = "Account inactive",
                    Detail = "User account is inactive or missing."
                });
            }

            var role = await _roleRepository.GetByIdAsync(user.RoleId ?? Guid.Empty);
            if (role == null)
            {
                return Unauthorized(new ProblemDetails
                {
                    Status = 401,
                    Title = "Invalid account configuration",
                    Detail = "User has no assigned role."
                });
            }

            var cookieMode = useCookie || hasCookie;
            var response = await IssueSessionResponseAsync(user, role, cookieMode, stored);

            await _securityAuditLogger.LogAsync(
                "Authentication",
                "TokenRefreshed",
                user.Id,
                user.Id.ToString(),
                new { cookieMode },
                organizationId: user.OrganizationId);

            return Ok(response);
        }

        [AllowAnonymous]
        [HttpGet("session")]
        public async Task<IActionResult> GetSession()
        {
            if (!(User.Identity?.IsAuthenticated ?? false) || !_currentUser.UserId.HasValue)
            {
                var hasRefreshCookie = Request.Cookies.TryGetValue(CsrfProtectionMiddleware.RefreshCookieName, out var rawRefresh) &&
                    !string.IsNullOrWhiteSpace(rawRefresh);

                if (hasRefreshCookie && !Request.Cookies.ContainsKey(CsrfProtectionMiddleware.XsrfCookieName))
                {
                    SetXsrfCookie(DateTimeOffset.UtcNow.Add(RefreshTokenLifetime));
                }

                return Ok(new { authenticated = false, canRefresh = hasRefreshCookie });
            }

            var user = await _userRepository.GetByIdAsync(_currentUser.UserId.Value);
            if (user == null || !user.IsActive)
            {
                ClearAuthCookies();
                return Ok(new { authenticated = false, canRefresh = false });
            }

            if (Request.Cookies.ContainsKey(CsrfProtectionMiddleware.AuthCookieName) &&
                !Request.Cookies.ContainsKey(CsrfProtectionMiddleware.XsrfCookieName))
            {
                SetXsrfCookie(DateTimeOffset.UtcNow.Add(RefreshTokenLifetime));
            }

            var org = await ResolveOrganizationSummaryAsync(user.OrganizationId);

            return Ok(new
            {
                authenticated = true,
                userId = user.Id,
                userName = user.UserName,
                role = _currentUser.Role ?? "Employee",
                organizationId = user.OrganizationId,
                organizationName = org.Name,
                organizationSlug = org.Slug,
                mustChangePassword = user.MustChangePassword
            });
        }

        [Authorize]
        [HttpGet("organization")]
        public async Task<ActionResult<OrganizationSummaryDto>> GetCurrentOrganization()
        {
            var orgId = _currentUser.OrganizationId ?? SystemOrganizationIds.DefaultOrganizationId;
            var org = await ResolveOrganizationSummaryAsync(orgId);
            return Ok(new OrganizationSummaryDto
            {
                Id = orgId,
                Name = org.Name,
                Slug = org.Slug
            });
        }

        [AllowAnonymous]
        [HttpPost("logout")]
        public async Task<IActionResult> Logout()
        {
            var userId = _currentUser.UserId;
            if (!userId.HasValue &&
                Request.Cookies.TryGetValue(CsrfProtectionMiddleware.RefreshCookieName, out var rawRefresh) &&
                !string.IsNullOrWhiteSpace(rawRefresh))
            {
                var hash = InviteCodeHelper.HashCode(rawRefresh);
                var token = (await _refreshTokenRepository.FindAsync(t => t.TokenHash == hash)).FirstOrDefault();
                userId = token?.UserId;
            }

            if (userId.HasValue)
            {
                var user = await _userRepository.GetByIdAsync(userId.Value);
                if (user != null)
                {
                    user.TokenVersion++;
                    _userRepository.Update(user);
                    await _userRepository.SaveChangesAsync();
                }

                await RevokeUserRefreshTokensAsync(userId.Value);

                await _securityAuditLogger.LogAsync(
                    "Authentication",
                    "Logout",
                    userId,
                    userId.Value.ToString());
            }

            ClearAuthCookies();
            return NoContent();
        }

        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordDto dto)
        {
            var normalizedEmail = dto.Email.Trim().ToLowerInvariant();
            var user = await ResolveUserForUnscopedAuthAsync(normalizedEmail, byEmail: true, dto.OrganizationSlug);

            if (user != null && user.IsActive)
            {
                var resetCode = InviteCodeHelper.GenerateCode(16);
                user.PasswordResetTokenHash = InviteCodeHelper.HashCode(resetCode);
                user.PasswordResetExpiresAt = DateTime.UtcNow.Add(PasswordResetLifetime);
                _userRepository.Update(user);
                await _userRepository.SaveChangesAsync();

                var baseUrl = _configuration["Email:FrontendBaseUrl"]?.TrimEnd('/');
                var resetHint = !string.IsNullOrWhiteSpace(baseUrl)
                    ? $"{baseUrl}/reset-password?email={Uri.EscapeDataString(user.Email)}&token={Uri.EscapeDataString(resetCode)}"
                    : resetCode;

                await _emailSender.SendAsync(
                    user.Email,
                    "WorkforceHub Password Reset",
                    $"Hello {user.FullName},\n\nUse the following password reset token within 30 minutes:\n\n{resetCode}\n\nReset link: {resetHint}");

                await _securityAuditLogger.LogAsync(
                    "Authentication",
                    "PasswordResetRequested",
                    user.Id,
                    user.Id.ToString(),
                    organizationId: user.OrganizationId);
            }

            return Ok(new
            {
                message = "If an active account exists for that email address, password reset instructions have been sent."
            });
        }

        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto dto)
        {
            var normalizedEmail = dto.Email.Trim().ToLowerInvariant();
            var user = await ResolveUserForUnscopedAuthAsync(normalizedEmail, byEmail: true, dto.OrganizationSlug);

            if (user == null ||
                !user.IsActive ||
                !InviteCodeHelper.VerifyCode(dto.Token, user.PasswordResetTokenHash, user.PasswordResetExpiresAt))
            {
                await _securityAuditLogger.LogAsync(
                    "Authentication",
                    "PasswordResetRejected",
                    user?.Id,
                    normalizedEmail,
                    organizationId: user?.OrganizationId);

                throw new BusinessRuleException("Invalid or expired password reset token.");
            }

            user.PasswordHash = _passwordHasher.HashPassword(dto.NewPassword);
            user.PasswordResetTokenHash = null;
            user.PasswordResetExpiresAt = null;
            user.MustChangePassword = false;
            user.FailedLoginCount = 0;
            user.LockoutEndUtc = null;
            user.TokenVersion++;
            _userRepository.Update(user);
            await _userRepository.SaveChangesAsync();

            await RevokeUserRefreshTokensAsync(user.Id);

            await _securityAuditLogger.LogAsync(
                "Authentication",
                "PasswordResetCompleted",
                user.Id,
                user.Id.ToString(),
                organizationId: user.OrganizationId);

            ClearAuthCookies();
            return Ok(new { message = "Password has been reset successfully. You may now sign in." });
        }

        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterDto registerDto)
        {
            var roles = await _roleRepository.FindAsync(r => r.Name == "Employee");
            var employeeRole = roles.FirstOrDefault()
                ?? throw new InvalidOperationException("Default 'Employee' role is missing from the database.");

            var targetOrg = await ResolveOrganizationAsync(registerDto.OrganizationSlug)
                ?? throw new BusinessRuleException("Specified organization was not found or is inactive.");

            var user = await CreateUserInternalAsync(
                registerDto.Username,
                registerDto.Email,
                registerDto.Password,
                registerDto.FullName,
                employeeRole.Id,
                targetOrg.Id,
                isAdminCreated: false,
                inviteCode: registerDto.InviteCode);

            return Ok(new
            {
                message = "User registered successfully.",
                userId = user.Id,
                userName = user.UserName,
                role = employeeRole.Name,
                organizationId = targetOrg.Id,
                organizationSlug = targetOrg.Slug
            });
        }

        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [HttpPost("register-organization")]
        public async Task<ActionResult<AuthResponseDto>> RegisterOrganization(
            [FromBody] RegisterOrganizationDto dto,
            [FromQuery] bool useCookie = false)
        {
            var normalizedSlug = dto.OrganizationSlug.Trim().ToLowerInvariant();
            var existingOrg = (await _organizationRepository.FindAsync(o => o.Slug.ToLower() == normalizedSlug))
                .FirstOrDefault();
            if (existingOrg != null)
                throw new ConflictException($"Organization slug '{normalizedSlug}' is already in use.");

            var roles = await _roleRepository.FindAsync(r => r.Name == "Admin");
            var adminRole = roles.FirstOrDefault()
                ?? throw new InvalidOperationException("Default 'Admin' role is missing from the database.");

            var org = new Organization
            {
                Id = Guid.NewGuid(),
                Name = dto.OrganizationName.Trim(),
                Slug = normalizedSlug,
                IsActive = true,
                CreatedDate = DateTime.UtcNow
            };
            await _organizationRepository.AddAsync(org);
            await _organizationRepository.SaveChangesAsync();

            var adminUser = await CreateUserInternalAsync(
                dto.AdminUsername,
                dto.AdminEmail,
                dto.Password,
                dto.FullName,
                adminRole.Id,
                org.Id,
                isAdminCreated: true);

            var response = await IssueSessionResponseAsync(adminUser, adminRole, useCookie);
            await _securityAuditLogger.LogAsync(
                "Organization",
                "OrganizationCreated",
                adminUser.Id,
                org.Id.ToString(),
                new { orgName = org.Name, slug = org.Slug },
                organizationId: org.Id);

            return Ok(response);
        }

        [Authorize]
        [EnableRateLimiting("auth")]
        [HttpPost("change-password")]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto dto)
        {
            if (!_currentUser.UserId.HasValue)
                return Unauthorized();

            var user = await _userRepository.GetByIdAsync(_currentUser.UserId.Value);
            if (user == null)
                return NotFound(new ProblemDetails
                {
                    Status = 404,
                    Title = "User not found",
                    Detail = "User account was not found."
                });

            if (!_passwordHasher.VerifyPassword(dto.CurrentPassword, user.PasswordHash))
                throw new BusinessRuleException("Current password is incorrect.");

            user.PasswordHash = _passwordHasher.HashPassword(dto.NewPassword);
            user.MustChangePassword = false;
            user.TokenVersion++;
            _userRepository.Update(user);
            await _userRepository.SaveChangesAsync();

            await RevokeUserRefreshTokensAsync(user.Id);

            await _securityAuditLogger.LogAsync(
                "Authentication",
                "PasswordChanged",
                user.Id,
                user.Id.ToString(),
                new { userName = user.UserName });

            if (Request.Cookies.ContainsKey(CsrfProtectionMiddleware.AuthCookieName))
            {
                ClearAuthCookies();
            }

            return Ok(new { message = "Password updated successfully." });
        }

        [Authorize(Roles = "Admin")]
        [HttpGet("users")]
        public async Task<ActionResult> GetUsers()
        {
            var users = (await _userRepository.GetAllAsync()).OrderBy(u => u.UserName).ToList();
            var result = await MapUserSummariesAsync(users);
            return Ok(result);
        }

        [Authorize(Roles = "Admin")]
        [HttpGet("users/paged")]
        public async Task<ActionResult<PagedResult<UserSummaryDto>>> GetUsersPaged(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] string? search = null,
            [FromQuery] string? role = null)
        {
            var searchText = string.IsNullOrWhiteSpace(search) ? null : search.Trim().ToLowerInvariant();
            var roleText = string.IsNullOrWhiteSpace(role) ? null : role.Trim().ToLowerInvariant();

            Guid? matchingRoleId = null;
            if (roleText != null)
            {
                var matchedRole = (await _roleRepository.FindAsync(r => r.Name.ToLower() == roleText)).FirstOrDefault();
                if (matchedRole == null)
                {
                    return Ok(new PagedResult<UserSummaryDto>
                    {
                        Items = Array.Empty<UserSummaryDto>(),
                        TotalCount = 0,
                        Page = Math.Max(1, page),
                        PageSize = Math.Clamp(pageSize, 1, 100)
                    });
                }
                matchingRoleId = matchedRole.Id;
            }

            List<Guid> linkedEmployeeUserIds = new();
            if (searchText != null)
            {
                linkedEmployeeUserIds = (await _employeeRepository.QueryAsync(q =>
                    q.Where(e =>
                        e.ApplicationUserId != null &&
                        (e.FirstName + " " + e.LastName).ToLower().Contains(searchText))))
                    .Select(e => e.ApplicationUserId!.Value)
                    .Distinct()
                    .ToList();
            }

            var (items, totalCount) = await _userRepository.GetPagedAsync(
                page,
                pageSize,
                q =>
                {
                    if (matchingRoleId.HasValue)
                        q = q.Where(u => u.RoleId == matchingRoleId.Value);

                    if (searchText != null)
                    {
                        q = q.Where(u =>
                            u.UserName.ToLower().Contains(searchText) ||
                            u.Email.ToLower().Contains(searchText) ||
                            u.FullName.ToLower().Contains(searchText) ||
                            linkedEmployeeUserIds.Contains(u.Id));
                    }

                    return q;
                },
                q => q.OrderBy(u => u.UserName));

            var summaries = await MapUserSummariesAsync(items);
            return Ok(new PagedResult<UserSummaryDto>
            {
                Items = summaries,
                TotalCount = totalCount,
                Page = Math.Max(1, page),
                PageSize = Math.Clamp(pageSize, 1, 100)
            });
        }

        private async Task<List<UserSummaryDto>> MapUserSummariesAsync(IReadOnlyCollection<ApplicationUser> users)
        {
            var roles = (await _roleRepository.GetAllAsync()).ToDictionary(r => r.Id, r => r.Name);
            var userIds = users.Select(u => u.Id).ToList();
            var employees = userIds.Count > 0
                ? (await _employeeRepository.FindAsync(e =>
                    e.ApplicationUserId.HasValue && userIds.Contains(e.ApplicationUserId.Value)))
                    .GroupBy(e => e.ApplicationUserId!.Value)
                    .ToDictionary(g => g.Key, g => g.First())
                : new Dictionary<Guid, Employee>();

            var nowUtc = DateTime.UtcNow;
            return users.Select(u =>
            {
                string roleName = u.RoleId.HasValue && roles.TryGetValue(u.RoleId.Value, out var rName)
                    ? rName
                    : "Unassigned";
                employees.TryGetValue(u.Id, out var linkedEmp);
                var isLockedOut = u.LockoutEndUtc.HasValue && u.LockoutEndUtc.Value > nowUtc;

                return new UserSummaryDto
                {
                    Id = u.Id,
                    UserName = u.UserName,
                    Email = u.Email,
                    FullName = u.FullName,
                    Role = roleName,
                    IsActive = u.IsActive,
                    IsLockedOut = isLockedOut,
                    TwoFactorEnabled = u.TwoFactorEnabled,
                    LockoutEndUtc = isLockedOut ? u.LockoutEndUtc : null,
                    CreatedDate = u.CreatedDate,
                    LinkedEmployeeId = linkedEmp?.Id,
                    LinkedEmployeeName = linkedEmp != null ? $"{linkedEmp.FirstName} {linkedEmp.LastName}".Trim() : null
                };
            }).ToList();
        }

        [Authorize(Roles = "Admin")]
        [HttpPost("users")]
        public async Task<IActionResult> CreateUser([FromBody] AdminCreateUserDto dto)
        {
            var normalizedRole = dto.RoleName.Trim().ToLowerInvariant();
            var roles = await _roleRepository.FindAsync(r => r.Name.ToLower() == normalizedRole);
            var role = roles.FirstOrDefault();
            if (role == null)
                throw new BusinessRuleException($"Role '{dto.RoleName}' does not exist.");

            var targetOrgId = _currentUser.OrganizationId ?? SystemOrganizationIds.DefaultOrganizationId;
            var user = await CreateUserInternalAsync(
                dto.Username,
                dto.Email,
                dto.Password,
                dto.FullName,
                role.Id,
                targetOrgId,
                isAdminCreated: true);

            return Ok(new
            {
                message = "User created successfully.",
                userId = user.Id,
                userName = user.UserName,
                role = role.Name
            });
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("users/{id:guid}/status")]
        public async Task<IActionResult> UpdateUserStatus(Guid id, [FromBody] UpdateUserStatusDto dto)
        {
            if (_currentUser.UserId == id && !dto.IsActive)
                throw new BusinessRuleException("You cannot deactivate your own account.");

            var user = await _userRepository.GetByIdAsync(id);
            if (user == null)
                return NotFound();

            user.IsActive = dto.IsActive;
            user.TokenVersion++;
            if (dto.IsActive)
            {
                user.FailedLoginCount = 0;
                user.LockoutEndUtc = null;
            }
            _userRepository.Update(user);
            await _userRepository.SaveChangesAsync();

            if (!dto.IsActive)
            {
                await RevokeUserRefreshTokensAsync(user.Id);
            }

            return NoContent();
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("users/{id:guid}/role")]
        public async Task<IActionResult> UpdateUserRole(Guid id, [FromBody] UpdateUserRoleDto dto)
        {
            if (_currentUser.UserId == id)
                throw new BusinessRuleException("You cannot change your own role.");

            var user = await _userRepository.GetByIdAsync(id);
            if (user == null)
                return NotFound();

            var normalizedRole = dto.RoleName.Trim().ToLowerInvariant();
            var role = (await _roleRepository.FindAsync(r => r.Name.ToLower() == normalizedRole)).FirstOrDefault();
            if (role == null)
                throw new BusinessRuleException($"Role '{dto.RoleName}' does not exist.");

            user.RoleId = role.Id;
            user.TokenVersion++;
            _userRepository.Update(user);
            await _userRepository.SaveChangesAsync();

            await RevokeUserRefreshTokensAsync(user.Id);

            await _securityAuditLogger.LogAsync(
                "Authentication",
                "UserRoleChanged",
                _currentUser.UserId,
                user.Id.ToString(),
                new { targetUserName = user.UserName, role = role.Name });

            return NoContent();
        }

        [Authorize(Roles = "Admin")]
        [HttpPost("users/{id:guid}/reset-2fa")]
        public async Task<IActionResult> AdminResetTwoFactor(Guid id)
        {
            var user = await _userRepository.GetByIdAsync(id);
            if (user == null)
                return NotFound();

            ClearTwoFactorState(user);
            user.TokenVersion++;
            _userRepository.Update(user);
            await _userRepository.SaveChangesAsync();

            await RevokeUserRefreshTokensAsync(user.Id);

            await _securityAuditLogger.LogAsync(
                "Authentication",
                "AdminResetTwoFactor",
                _currentUser.UserId,
                user.Id.ToString(),
                new { targetUserName = user.UserName });

            return NoContent();
        }

        [Authorize(Roles = "Admin")]
        [HttpGet("roles")]
        public async Task<ActionResult> GetRoles()
        {
            var roles = await _roleRepository.GetAllAsync();
            return Ok(roles.Select(r => new RoleDto
            {
                Id = r.Id,
                Name = r.Name,
                Description = r.Description
            }));
        }

        private async Task<Organization?> ResolveOrganizationAsync(string? organizationSlug)
        {
            if (string.IsNullOrWhiteSpace(organizationSlug))
            {
                return await _organizationRepository.GetByIdAsync(SystemOrganizationIds.DefaultOrganizationId);
            }

            var normalized = organizationSlug.Trim().ToLowerInvariant();
            return (await _organizationRepository.FindAsync(o =>
                o.IsActive && o.Slug.ToLower() == normalized))
                .FirstOrDefault();
        }

        private async Task<ApplicationUser?> ResolveUserForUnscopedAuthAsync(
            string normalizedIdentifier,
            bool byEmail,
            string? organizationSlug)
        {
            var matches = await _userRepository.QueryUnscopedAsync(q => byEmail
                ? q.Where(u => u.Email.ToLower() == normalizedIdentifier)
                : q.Where(u => u.UserName.ToLower() == normalizedIdentifier));

            if (!string.IsNullOrWhiteSpace(organizationSlug))
            {
                var org = await ResolveOrganizationAsync(organizationSlug);
                return org == null ? null : matches.FirstOrDefault(u => u.OrganizationId == org.Id);
            }

            if (matches.Count == 1)
                return matches[0];

            return matches.FirstOrDefault(u => u.OrganizationId == SystemOrganizationIds.DefaultOrganizationId);
        }

        private async Task<(string Name, string Slug)> ResolveOrganizationSummaryAsync(Guid organizationId)
        {
            var org = await _organizationRepository.GetByIdAsync(organizationId);
            return org != null
                ? (org.Name, org.Slug)
                : (SystemOrganizationIds.DefaultOrganizationName, SystemOrganizationIds.DefaultOrganizationSlug);
        }

        private async Task<ApplicationUser> CreateUserInternalAsync(
            string username,
            string email,
            string password,
            string fullName,
            Guid roleId,
            Guid organizationId,
            bool isAdminCreated,
            string? inviteCode = null)
        {
            var normalizedUsername = username.Trim().ToLowerInvariant();
            var normalizedEmail = email.Trim().ToLowerInvariant();

            var existingUsers = await _userRepository.QueryUnscopedAsync(q => q.Where(u =>
                u.OrganizationId == organizationId &&
                (u.UserName.ToLower() == normalizedUsername || u.Email.ToLower() == normalizedEmail)));

            if (existingUsers.Any(u => u.UserName.ToLower() == normalizedUsername))
                throw new ConflictException($"Username '{username}' is already taken in this organization.");

            if (existingUsers.Any(u => u.Email.ToLower() == normalizedEmail))
                throw new ConflictException($"Email '{email}' is already registered in this organization.");

            var matchingEmployees = await _employeeRepository.QueryUnscopedAsync(q => q.Where(e =>
                e.OrganizationId == organizationId &&
                e.Email.ToLower() == normalizedEmail));
            var employee = matchingEmployees.FirstOrDefault();

            var isVerified = isAdminCreated;
            Employee? employeeToLink = null;

            if (!isAdminCreated)
            {
                if (employee != null)
                {
                    if (employee.ApplicationUserId.HasValue)
                        throw new ConflictException("This employee profile is already linked to a user account.");

                    if (!InviteCodeHelper.VerifyCode(inviteCode, employee.InviteTokenHash, employee.InviteTokenExpiresAt))
                    {
                        await _securityAuditLogger.LogAsync(
                            "Authentication",
                            "RegistrationInviteRejected",
                            null,
                            employee.Id.ToString(),
                            new { email = email.Trim() });

                        throw new ForbiddenAccessException(
                            "A valid administrator invitation code is required to link your account to this employee profile.");
                    }

                    isVerified = true;
                    employeeToLink = employee;
                }
                else if (!string.IsNullOrWhiteSpace(inviteCode))
                {
                    throw new BusinessRuleException("Invalid or expired invitation code for this email address.");
                }
            }
            else if (employee != null && employee.ApplicationUserId == null)
            {
                employeeToLink = employee;
            }

            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                OrganizationId = organizationId,
                UserName = username.Trim(),
                Email = email.Trim(),
                PasswordHash = _passwordHasher.HashPassword(password),
                FullName = fullName.Trim(),
                RoleId = roleId,
                IsActive = true,
                IsEmailVerified = isVerified,
                CreatedDate = DateTime.UtcNow
            };

            await _userRepository.AddAsync(user);
            await _userRepository.SaveChangesAsync();

            if (employeeToLink != null)
            {
                employeeToLink.ApplicationUserId = user.Id;
                employeeToLink.InviteTokenHash = null;
                employeeToLink.InviteTokenExpiresAt = null;
                employeeToLink.UpdatedDate = DateTime.UtcNow;
                _employeeRepository.Update(employeeToLink);
                await _employeeRepository.SaveChangesAsync();
            }

            return user;
        }

        private async Task<AuthResponseDto> IssueSessionResponseAsync(
            ApplicationUser user,
            ApplicationRole role,
            bool useCookie,
            RefreshToken? rotatedFrom = null)
        {
            var accessToken = _tokenService.GenerateToken(user, role);
            var accessMinutes = int.TryParse(_configuration["Jwt:AccessTokenMinutes"], out var mins) && mins > 0
                ? mins
                : 15;
            var accessExpiresAt = DateTime.UtcNow.AddMinutes(accessMinutes);
            var refreshExpiresAt = DateTime.UtcNow.Add(RefreshTokenLifetime);

            var rawRefreshToken = InviteCodeHelper.GenerateCode(32);
            var newRefreshHash = InviteCodeHelper.HashCode(rawRefreshToken);

            if (rotatedFrom != null)
            {
                rotatedFrom.RevokedAt = DateTime.UtcNow;
                rotatedFrom.ReplacedByTokenHash = newRefreshHash;
                _refreshTokenRepository.Update(rotatedFrom);
            }

            await _refreshTokenRepository.AddAsync(new RefreshToken
            {
                Id = Guid.NewGuid(),
                OrganizationId = user.OrganizationId,
                UserId = user.Id,
                TokenHash = newRefreshHash,
                CreatedAt = DateTime.UtcNow,
                ExpiresAt = refreshExpiresAt,
                CreatedByIp = _currentUser.IpAddress
            });
            await _refreshTokenRepository.SaveChangesAsync();

            if (useCookie)
            {
                IssueAuthCookies(accessToken, accessExpiresAt, rawRefreshToken, refreshExpiresAt);
            }

            var org = await ResolveOrganizationSummaryAsync(user.OrganizationId);

            return new AuthResponseDto
            {
                Token = useCookie ? null : accessToken,
                RefreshToken = useCookie ? null : rawRefreshToken,
                UserId = user.Id,
                UserName = user.UserName,
                Role = role.Name,
                OrganizationId = user.OrganizationId,
                OrganizationName = org.Name,
                OrganizationSlug = org.Slug,
                ExpiresAt = accessExpiresAt,
                MustChangePassword = user.MustChangePassword
            };
        }

        private static void ClearTwoFactorState(ApplicationUser user)
        {
            user.TwoFactorEnabled = false;
            user.TotpSecret = null;
            user.PendingTotpSecret = null;
            user.RecoveryCodesHashesJson = null;
            user.MfaChallengeTokenHash = null;
            user.MfaChallengeExpiresAt = null;
        }

        private async Task RevokeUserRefreshTokensAsync(Guid userId)
        {
            var activeTokens = (await _refreshTokenRepository.QueryUnscopedAsync(q => q.Where(t =>
                t.UserId == userId && t.RevokedAt == null))).ToList();

            if (activeTokens.Count == 0)
                return;

            var now = DateTime.UtcNow;
            foreach (var token in activeTokens)
            {
                token.RevokedAt = now;
                _refreshTokenRepository.Update(token);
            }

            await _refreshTokenRepository.SaveChangesAsync();
        }

        private void IssueAuthCookies(
            string jwt,
            DateTimeOffset accessExpiresAt,
            string refreshToken,
            DateTimeOffset refreshExpiresAt)
        {
            Response.Cookies.Append(
                CsrfProtectionMiddleware.AuthCookieName,
                jwt,
                new CookieOptions
                {
                    HttpOnly = true,
                    Secure = Request.IsHttps,
                    SameSite = SameSiteMode.Strict,
                    Path = "/",
                    Expires = accessExpiresAt
                });

            Response.Cookies.Append(
                CsrfProtectionMiddleware.RefreshCookieName,
                refreshToken,
                new CookieOptions
                {
                    HttpOnly = true,
                    Secure = Request.IsHttps,
                    SameSite = SameSiteMode.Strict,
                    Path = "/api/Auth",
                    Expires = refreshExpiresAt
                });

            SetXsrfCookie(refreshExpiresAt);
        }

        private void SetXsrfCookie(DateTimeOffset expiresAt)
        {
            var xsrfToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            Response.Cookies.Append(
                CsrfProtectionMiddleware.XsrfCookieName,
                xsrfToken,
                new CookieOptions
                {
                    HttpOnly = false,
                    Secure = Request.IsHttps,
                    SameSite = SameSiteMode.Strict,
                    Path = "/",
                    Expires = expiresAt
                });
        }

        private void ClearAuthCookies()
        {
            Response.Cookies.Delete(
                CsrfProtectionMiddleware.AuthCookieName,
                new CookieOptions
                {
                    Path = "/",
                    Secure = Request.IsHttps,
                    SameSite = SameSiteMode.Strict
                });
            Response.Cookies.Delete(
                CsrfProtectionMiddleware.RefreshCookieName,
                new CookieOptions
                {
                    Path = "/api/Auth",
                    Secure = Request.IsHttps,
                    SameSite = SameSiteMode.Strict
                });
            Response.Cookies.Delete(
                CsrfProtectionMiddleware.XsrfCookieName,
                new CookieOptions
                {
                    Path = "/",
                    Secure = Request.IsHttps,
                    SameSite = SameSiteMode.Strict
                });
        }
    }
}
