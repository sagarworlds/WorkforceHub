using System;
using System.Linq;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Exceptions;
using EMS.Application.Interfaces;
using EMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EMS.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly IGenericRepository<ApplicationUser> _userRepository;
        private readonly IGenericRepository<ApplicationRole> _roleRepository;
        private readonly IGenericRepository<Employee> _employeeRepository;
        private readonly ITokenService _tokenService;
        private readonly IPasswordHasher _passwordHasher;
        private readonly ICurrentUserService _currentUser;

        public AuthController(
            IGenericRepository<ApplicationUser> userRepository,
            IGenericRepository<ApplicationRole> roleRepository,
            IGenericRepository<Employee> employeeRepository,
            ITokenService tokenService,
            IPasswordHasher passwordHasher,
            ICurrentUserService currentUser)
        {
            _userRepository = userRepository;
            _roleRepository = roleRepository;
            _employeeRepository = employeeRepository;
            _tokenService = tokenService;
            _passwordHasher = passwordHasher;
            _currentUser = currentUser;
        }

        [AllowAnonymous]
        [HttpPost("login")]
        public async Task<ActionResult<AuthResponseDto>> Login([FromBody] LoginDto loginDto)
        {
            var normalizedUsername = loginDto.Username.Trim().ToLowerInvariant();
            var users = await _userRepository.FindAsync(u => u.UserName.ToLower() == normalizedUsername);
            var user = users.FirstOrDefault();

            if (user == null || !_passwordHasher.VerifyPassword(loginDto.Password, user.PasswordHash))
            {
                return Unauthorized(new ProblemDetails
                {
                    Status = 401,
                    Title = "Authentication failed",
                    Detail = "Invalid username or password."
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
            return Ok(new AuthResponseDto
            {
                Token = token,
                UserName = user.UserName,
                Role = role.Name,
                ExpiresAt = DateTime.UtcNow.AddDays(1)
            });
        }

        [AllowAnonymous]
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
                employeeRole.Id);

            return Ok(new
            {
                message = "User registered successfully.",
                userId = user.Id,
                userName = user.UserName,
                role = employeeRole.Name
            });
        }

        [Authorize]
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
            _userRepository.Update(user);
            await _userRepository.SaveChangesAsync();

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
                role.Id);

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
            Guid roleId)
        {
            var normalizedUsername = username.Trim().ToLowerInvariant();
            var normalizedEmail = email.Trim().ToLowerInvariant();

            var existingUsers = await _userRepository.FindAsync(u =>
                u.UserName.ToLower() == normalizedUsername || u.Email.ToLower() == normalizedEmail);

            if (existingUsers.Any(u => u.UserName.ToLower() == normalizedUsername))
                throw new ConflictException($"Username '{username}' is already taken.");

            if (existingUsers.Any(u => u.Email.ToLower() == normalizedEmail))
                throw new ConflictException($"Email '{email}' is already registered.");

            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = username.Trim(),
                Email = email.Trim(),
                PasswordHash = _passwordHasher.HashPassword(password),
                FullName = fullName.Trim(),
                RoleId = roleId,
                IsActive = true,
                CreatedDate = DateTime.UtcNow
            };

            await _userRepository.AddAsync(user);
            await _userRepository.SaveChangesAsync();

            // Auto-link existing unlinked Employee record if email matches
            var employees = await _employeeRepository.FindAsync(e =>
                e.ApplicationUserId == null && e.Email.ToLower() == normalizedEmail);
            var employee = employees.FirstOrDefault();
            if (employee != null)
            {
                employee.ApplicationUserId = user.Id;
                employee.UpdatedDate = DateTime.UtcNow;
                _employeeRepository.Update(employee);
                await _employeeRepository.SaveChangesAsync();
            }

            return user;
        }
    }
}
