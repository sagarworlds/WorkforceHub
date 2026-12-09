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

namespace EMS.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private const int MaxFailedLoginAttempts = 5;
        private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
        private readonly IGenericRepository<ApplicationUser> _userRepository;
        private readonly IGenericRepository<ApplicationRole> _roleRepository;
        private readonly IGenericRepository<Employee> _employeeRepository;
        private readonly ITokenService _tokenService;
        private readonly IPasswordHasher _passwordHasher;
        private readonly ICurrentUserService _currentUser;
        private readonly ISecurityAuditLogger _securityAuditLogger;

        public AuthController(
            IGenericRepository<ApplicationUser> userRepository,
            IGenericRepository<ApplicationRole> roleRepository,
            IGenericRepository<Employee> employeeRepository,
            ITokenService tokenService,
            IPasswordHasher passwordHasher,
            ICurrentUserService currentUser,
            ISecurityAuditLogger securityAuditLogger)
        {
            _userRepository = userRepository;
            _roleRepository = roleRepository;
            _employeeRepository = employeeRepository;
            _tokenService = tokenService;
            _passwordHasher = passwordHasher;
            _currentUser = currentUser;
            _securityAuditLogger = securityAuditLogger;
        }

        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [HttpPost("login")]
        public async Task<ActionResult<AuthResponseDto>> Login(
            [FromBody] LoginDto loginDto,
            [FromQuery] bool useCookie = false)
        {
            var normalizedUsername = loginDto.Username.Trim().ToLowerInvariant();
            var users = await _userRepository.FindAsync(u => u.UserName.ToLower() == normalizedUsername);
            var user = users.FirstOrDefault();

            if (user != null && user.LockoutEndUtc.HasValue && user.LockoutEndUtc.Value > DateTime.UtcNow)
            {
                await _securityAuditLogger.LogAsync(
                    "Authentication",
                    "LoginBlockedLocked",
                    user.Id,
                    user.Id.ToString(),
                    new { userName = user.UserName });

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
                    }

                    _userRepository.Update(user);
                    await _userRepository.SaveChangesAsync();

                    await _securityAuditLogger.LogAsync(
                        "Authentication",
                        lockedNow ? "AccountLocked" : "LoginFailed",
                        user.Id,
                        user.Id.ToString(),
                        new { userName = user.UserName, failedAttempts = user.FailedLoginCount });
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
                    new { userName = user.UserName });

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

            var token = _tokenService.GenerateToken(user, role);
            var expiresAt = DateTime.UtcNow.AddDays(1);
            await _securityAuditLogger.LogAsync(
                "Authentication",
                "LoginSuccess",
                user.Id,
                user.Id.ToString(),
                new { userName = user.UserName, role = role.Name, cookieMode = useCookie });

            if (useCookie)
            {
                IssueAuthCookies(token, expiresAt);
            }

            return Ok(new AuthResponseDto
            {
                Token = useCookie ? null : token,
                UserId = user.Id,
                UserName = user.UserName,
                Role = role.Name,
                ExpiresAt = expiresAt,
                MustChangePassword = user.MustChangePassword
            });
        }

        [AllowAnonymous]
        [HttpGet("session")]
        public async Task<IActionResult> GetSession()
        {
            if (!(User.Identity?.IsAuthenticated ?? false) || !_currentUser.UserId.HasValue)
            {
                return Ok(new { authenticated = false });
            }

            var user = await _userRepository.GetByIdAsync(_currentUser.UserId.Value);
            if (user == null || !user.IsActive)
            {
                ClearAuthCookies();
                return Ok(new { authenticated = false });
            }

            if (Request.Cookies.ContainsKey(CsrfProtectionMiddleware.AuthCookieName) &&
                !Request.Cookies.ContainsKey(CsrfProtectionMiddleware.XsrfCookieName))
            {
                SetXsrfCookie(DateTimeOffset.UtcNow.AddDays(1));
            }

            return Ok(new
            {
                authenticated = true,
                userId = user.Id,
                userName = user.UserName,
                role = _currentUser.Role ?? "Employee",
                mustChangePassword = user.MustChangePassword
            });
        }

        [AllowAnonymous]
        [HttpPost("logout")]
        public async Task<IActionResult> Logout()
        {
            if (_currentUser.UserId.HasValue)
            {
                var user = await _userRepository.GetByIdAsync(_currentUser.UserId.Value);
                if (user != null)
                {
                    user.TokenVersion++;
                    _userRepository.Update(user);
                    await _userRepository.SaveChangesAsync();
                }

                await _securityAuditLogger.LogAsync(
                    "Authentication",
                    "Logout",
                    _currentUser.UserId,
                    _currentUser.UserId.Value.ToString());
            }

            ClearAuthCookies();
            return NoContent();
        }

        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterDto registerDto)
        {
            var roles = await _roleRepository.FindAsync(r => r.Name == "Employee");
            var employeeRole = roles.FirstOrDefault()
                ?? throw new InvalidOperationException("Default 'Employee' role is missing from the database.");

            var user = await CreateUserInternalAsync(
                registerDto.Username,
                registerDto.Email,
                registerDto.Password,
                registerDto.FullName,
                employeeRole.Id,
                isAdminCreated: false,
                inviteCode: registerDto.InviteCode);

            return Ok(new
            {
                message = "User registered successfully.",
                userId = user.Id,
                userName = user.UserName,
                role = employeeRole.Name
            });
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
            var roles = (await _roleRepository.GetAllAsync()).ToDictionary(r => r.Id, r => r.Name);
            var employees = (await _employeeRepository.GetAllAsync())
                .Where(e => e.ApplicationUserId.HasValue)
                .GroupBy(e => e.ApplicationUserId!.Value)
                .ToDictionary(g => g.Key, g => g.First());

            var result = users.Select(u =>
            {
                string roleName = u.RoleId.HasValue && roles.TryGetValue(u.RoleId.Value, out var rName)
                    ? rName
                    : "Unassigned";
                employees.TryGetValue(u.Id, out var linkedEmp);

                return new UserSummaryDto
                {
                    Id = u.Id,
                    UserName = u.UserName,
                    Email = u.Email,
                    FullName = u.FullName,
                    Role = roleName,
                    IsActive = u.IsActive,
                    CreatedDate = u.CreatedDate,
                    LinkedEmployeeId = linkedEmp?.Id,
                    LinkedEmployeeName = linkedEmp != null ? $"{linkedEmp.FirstName} {linkedEmp.LastName}".Trim() : null
                };
            }).ToList();

            return Ok(result);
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

            var user = await CreateUserInternalAsync(
                dto.Username,
                dto.Email,
                dto.Password,
                dto.FullName,
                role.Id,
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

        private async Task<ApplicationUser> CreateUserInternalAsync(
            string username,
            string email,
            string password,
            string fullName,
            Guid roleId,
            bool isAdminCreated,
            string? inviteCode = null)
        {
            var normalizedUsername = username.Trim().ToLowerInvariant();
            var normalizedEmail = email.Trim().ToLowerInvariant();

            var existingUsers = await _userRepository.FindAsync(u =>
                u.UserName.ToLower() == normalizedUsername || u.Email.ToLower() == normalizedEmail);

            if (existingUsers.Any(u => u.UserName.ToLower() == normalizedUsername))
                throw new ConflictException($"Username '{username}' is already taken.");

            if (existingUsers.Any(u => u.Email.ToLower() == normalizedEmail))
                throw new ConflictException($"Email '{email}' is already registered.");

            var matchingEmployees = await _employeeRepository.FindAsync(e =>
                e.Email.ToLower() == normalizedEmail);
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

        private void IssueAuthCookies(string jwt, DateTimeOffset expiresAt)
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
                    Expires = expiresAt
                });

            SetXsrfCookie(expiresAt);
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
            var deleteOptions = new CookieOptions
            {
                Path = "/",
                Secure = Request.IsHttps,
                SameSite = SameSiteMode.Strict
            };
            Response.Cookies.Delete(CsrfProtectionMiddleware.AuthCookieName, deleteOptions);
            Response.Cookies.Delete(CsrfProtectionMiddleware.XsrfCookieName, deleteOptions);
        }
    }
}
