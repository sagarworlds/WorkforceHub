using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Exceptions;
using EMS.Application.Helpers;
using EMS.Application.Interfaces;
using EMS.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EMS.API.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class LeaveRequestsController : ApiControllerBase
    {
        private readonly ILeaveService _leaveService;
        private readonly IEmployeeService _employeeService;
        private readonly ISecurityAuditLogger _securityAuditLogger;

        public LeaveRequestsController(
            ILeaveService leaveService,
            IEmployeeService employeeService,
            ICurrentUserService currentUser,
            ISecurityAuditLogger securityAuditLogger) : base(currentUser)
        {
            _leaveService = leaveService;
            _employeeService = employeeService;
            _securityAuditLogger = securityAuditLogger;
        }

        [HttpGet]
        [Authorize(Roles = "Admin,Manager")]
        public async Task<ActionResult<IEnumerable<LeaveRequestDto>>> GetAll()
        {
            var (_, _, departmentId, _) = await ResolveTeamScopeAsync(_employeeService, null);
            var leaves = await _leaveService.GetAllAsync(departmentId);
            return Ok(leaves);
        }

        [HttpGet("paged")]
        public async Task<ActionResult<PagedResult<LeaveRequestDto>>> GetPaged(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] Guid? employeeId = null,
            [FromQuery] string? status = null,
            [FromQuery] string? search = null)
        {
            var (allowed, effectiveEmployeeId, departmentId, _) =
                await ResolveTeamScopeAsync(_employeeService, employeeId);
            if (!allowed)
                return Forbid();

            var result = await _leaveService.GetPagedAsync(page, pageSize, effectiveEmployeeId, status, search, departmentId);
            return Ok(result);
        }

        [HttpGet("calendar")]
        public async Task<ActionResult<IEnumerable<TeamLeaveCalendarItemDto>>> GetCalendar(
            [FromQuery] int? year = null,
            [FromQuery] int? month = null,
            [FromQuery] Guid? departmentId = null)
        {
            var now = DateTime.UtcNow;
            var items = await _leaveService.GetApprovedCalendarAsync(year ?? now.Year, month ?? now.Month, departmentId);
            return Ok(items);
        }

        [HttpGet("pending-count")]
        [Authorize(Roles = "Admin,Manager")]
        public async Task<ActionResult<object>> GetPendingCount()
        {
            Guid? departmentId = null;
            if (!CurrentUser.IsAdmin && CurrentUser.UserId.HasValue)
            {
                var self = await _employeeService.GetByUserIdAsync(CurrentUser.UserId.Value);
                if (self == null) return Ok(new { count = 0 });
                departmentId = self.DepartmentId;
            }

            var count = await _leaveService.GetPendingCountAsync(departmentId);
            return Ok(new { count });
        }

        [HttpGet("employee/{employeeId:guid}")]
        public async Task<ActionResult<IEnumerable<LeaveRequestDto>>> GetByEmployee(Guid employeeId)
        {
            if (!await CanViewOrReviewEmployeeAsync(_employeeService, employeeId))
                return Forbid();

            var leaves = await _leaveService.GetByEmployeeIdAsync(employeeId);
            return Ok(leaves);
        }

        [HttpGet("balances/me")]
        public async Task<ActionResult<IEnumerable<LeaveBalanceDto>>> GetMyBalances([FromQuery] int? year = null)
        {
            if (!CurrentUser.UserId.HasValue)
                return Unauthorized();

            var self = await _employeeService.GetByUserIdAsync(CurrentUser.UserId.Value);
            if (self == null)
                return NotFound(new ProblemDetails
                {
                    Status = 404,
                    Title = "Employee profile not found",
                    Detail = "No employee profile is linked to this user account."
                });

            var balances = await _leaveService.GetBalancesAsync(self.Id, year);
            return Ok(balances);
        }

        [HttpGet("balances/{employeeId:guid}")]
        public async Task<ActionResult<IEnumerable<LeaveBalanceDto>>> GetBalances(Guid employeeId, [FromQuery] int? year = null)
        {
            if (!await CanViewOrReviewEmployeeAsync(_employeeService, employeeId))
                return Forbid();

            var balances = await _leaveService.GetBalancesAsync(employeeId, year);
            return Ok(balances);
        }

        [HttpGet("export")]
        public async Task<IActionResult> ExportCsv([FromQuery] Guid? employeeId = null, [FromQuery] string? status = null)
        {
            var (allowed, effectiveEmployeeId, departmentId, _) =
                await ResolveTeamScopeAsync(_employeeService, employeeId);
            if (!allowed)
                return Forbid();

            var leaves = effectiveEmployeeId.HasValue
                ? await _leaveService.GetByEmployeeIdAsync(effectiveEmployeeId.Value)
                : await _leaveService.GetAllAsync(departmentId);

            if (!string.IsNullOrWhiteSpace(status))
            {
                leaves = leaves.Where(l => l.Status.Equals(status.Trim(), StringComparison.OrdinalIgnoreCase));
            }

            var headers = new[] { "Employee", "LeaveType", "StartDate", "EndDate", "TotalDays", "Status", "Reason", "ApprovalDate" };
            var csvBytes = CsvExporter.BuildCsv(headers, leaves, l => new[]
            {
                l.EmployeeName,
                l.LeaveType,
                l.StartDate.ToString("yyyy-MM-dd"),
                l.EndDate.ToString("yyyy-MM-dd"),
                l.TotalDays.ToString("0.##"),
                l.Status,
                l.Reason,
                l.ApprovalDate?.ToString("yyyy-MM-dd HH:mm")
            });

            await _securityAuditLogger.LogAsync(
                "LeaveRequest",
                "CsvExported",
                CurrentUser.UserId,
                employeeId?.ToString(),
                new { recordCount = leaves.Count(), status });

            return File(csvBytes, "text/csv", $"leave-requests-{DateTime.UtcNow:yyyyMMdd}.csv");
        }

        [HttpGet("{id:guid}/ics")]
        public async Task<IActionResult> ExportIcs(Guid id)
        {
            var leave = await _leaveService.GetByIdAsync(id);
            if (leave == null) return NotFound();

            if (!await CanViewOrReviewEmployeeAsync(_employeeService, leave.EmployeeId))
                return Forbid();

            if (!string.Equals(leave.Status, "Approved", StringComparison.OrdinalIgnoreCase))
                throw new BusinessRuleException("Calendar export (.ics) is available only for approved leave requests.");

            var icsBytes = CalendarExportHelper.BuildLeaveEventIcs(leave);
            return File(icsBytes, "text/calendar; charset=utf-8", $"leave-{leave.StartDate:yyyyMMdd}-{leave.EndDate:yyyyMMdd}.ics");
        }

        [HttpPost]
        public async Task<ActionResult<LeaveRequestDto>> Apply([FromBody] CreateLeaveRequestDto dto)
        {
            if (!await CanAccessEmployeeAsync(_employeeService, dto.EmployeeId))
                return Forbid();

            var result = await _leaveService.ApplyLeaveAsync(dto);
            return Ok(result);
        }

        [HttpPut("{id:guid}/status")]
        [Authorize(Roles = "Admin,Manager")]
        public async Task<IActionResult> UpdateStatus(Guid id, [FromBody] UpdateLeaveStatusDto dto)
        {
            if (!CurrentUser.UserId.HasValue)
                return Unauthorized();

            if (!CurrentUser.IsAdmin)
            {
                var existing = await _leaveService.GetByIdAsync(id);
                if (existing == null) return NotFound();

                var self = await _employeeService.GetByUserIdAsync(CurrentUser.UserId.Value);
                var target = await _employeeService.GetByIdAsync(existing.EmployeeId);
                if (self == null || target == null || target.DepartmentId != self.DepartmentId)
                    return Forbid();

                if (existing.EmployeeId == self.Id)
                    throw new ForbiddenAccessException("Managers cannot approve or reject their own leave requests.");
            }

            var result = await _leaveService.UpdateLeaveStatusAsync(id, dto.Status, CurrentUser.UserId.Value);
            if (!result) return NotFound();
            return NoContent();
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var existing = await _leaveService.GetByIdAsync(id);
            if (existing == null) return NotFound();

            if (!await CanAccessEmployeeAsync(_employeeService, existing.EmployeeId))
                return Forbid();

            var result = await _leaveService.DeleteLeaveRequestAsync(id, CurrentUser.IsAdmin);
            if (!result) return NotFound();
            return NoContent();
        }
    }
}
