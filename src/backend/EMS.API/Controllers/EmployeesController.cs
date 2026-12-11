using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Interfaces;
using EMS.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace EMS.API.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class EmployeesController : ApiControllerBase
    {
        private readonly IEmployeeService _employeeService;
        private readonly ISecurityAuditLogger _securityAuditLogger;
        private readonly IEmailSender _emailSender;
        private readonly ILogger<EmployeesController> _logger;

        public EmployeesController(
            IEmployeeService employeeService,
            ICurrentUserService currentUser,
            ISecurityAuditLogger securityAuditLogger,
            IEmailSender emailSender,
            ILogger<EmployeesController> logger)
            : base(currentUser)
        {
            _employeeService = employeeService;
            _securityAuditLogger = securityAuditLogger;
            _emailSender = emailSender;
            _logger = logger;
        }

        [HttpGet]
        [Authorize(Roles = "Admin,Manager")]
        public async Task<ActionResult<IEnumerable<EmployeeDto>>> GetAll()
        {
            Guid? departmentId = null;
            if (!CurrentUser.IsAdmin)
            {
                if (!CurrentUser.UserId.HasValue)
                    return Unauthorized();

                var self = await _employeeService.GetByUserIdAsync(CurrentUser.UserId.Value);
                if (self == null)
                    return Ok(Array.Empty<EmployeeDto>());

                departmentId = self.DepartmentId;
            }

            var employees = await _employeeService.GetAllAsync(departmentId);
            return Ok(employees);
        }

        [HttpGet("paged")]
        [Authorize(Roles = "Admin,Manager")]
        public async Task<ActionResult<PagedResult<EmployeeDto>>> GetPaged(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] string? search = null,
            [FromQuery] string? linked = null)
        {
            Guid? departmentId = null;
            if (!CurrentUser.IsAdmin)
            {
                if (!CurrentUser.UserId.HasValue)
                    return Unauthorized();

                var self = await _employeeService.GetByUserIdAsync(CurrentUser.UserId.Value);
                if (self == null)
                {
                    return Ok(new PagedResult<EmployeeDto>
                    {
                        Items = Array.Empty<EmployeeDto>(),
                        TotalCount = 0,
                        Page = Math.Max(1, page),
                        PageSize = Math.Clamp(pageSize, 1, 100)
                    });
                }

                departmentId = self.DepartmentId;
            }

            var result = await _employeeService.GetPagedAsync(page, pageSize, search, linked, departmentId);
            return Ok(result);
        }

        [HttpGet("me")]
        public async Task<ActionResult<EmployeeDto>> GetMe()
        {
            var userId = CurrentUser.UserId;
            if (!userId.HasValue)
                return Unauthorized();

            var employee = await _employeeService.GetByUserIdAsync(userId.Value);
            if (employee == null)
                return NotFound(new ProblemDetails
                {
                    Status = 404,
                    Title = "Employee profile not found",
                    Detail = "No employee profile is linked to this user account."
                });

            return Ok(employee);
        }

        [HttpGet("{id:guid}")]
        public async Task<ActionResult<EmployeeDto>> GetById(Guid id)
        {
            if (!await CanViewOrReviewEmployeeAsync(_employeeService, id))
                return Forbid();

            var employee = await _employeeService.GetByIdAsync(id);
            if (employee == null) return NotFound();
            return Ok(employee);
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<EmployeeDto>> Create([FromBody] CreateEmployeeDto dto)
        {
            var employee = await _employeeService.CreateAsync(dto);
            return CreatedAtAction(nameof(GetById), new { id = employee.Id }, employee);
        }

        [HttpPost("{id:guid}/invite")]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<EmployeeInviteDto>> GenerateInvite(Guid id)
        {
            var invite = await _employeeService.GenerateInviteAsync(id);
            await _securityAuditLogger.LogAsync(
                "Employee",
                "InviteGenerated",
                CurrentUser.UserId,
                id.ToString(),
                new { email = invite.Email });

            try
            {
                await _emailSender.SendAsync(
                    invite.Email,
                    "WorkforceHub Employee Invitation Code",
                    $"Hello {invite.EmployeeName},\n\nUse this single-use invitation code when registering your WorkforceHub account:\n\n{invite.InviteCode}\n\nThis code expires on {invite.ExpiresAt:u}.");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send invitation email to {Email}", invite.Email);
            }

            return Ok(invite);
        }

        [HttpPut("{id:guid}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateEmployeeDto dto)
        {
            var result = await _employeeService.UpdateAsync(id, dto);
            if (!result) return NotFound();
            return NoContent();
        }

        [HttpDelete("{id:guid}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var result = await _employeeService.DeleteAsync(id);
            if (!result) return NotFound();
            return NoContent();
        }
    }
}
