using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EMS.Application.DTOs;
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
    public class AttendanceController : ApiControllerBase
    {
        private readonly IAttendanceService _attendanceService;
        private readonly IEmployeeService _employeeService;
        private readonly ISecurityAuditLogger _securityAuditLogger;

        public AttendanceController(
            IAttendanceService attendanceService,
            IEmployeeService employeeService,
            ICurrentUserService currentUser,
            ISecurityAuditLogger securityAuditLogger) : base(currentUser)
        {
            _attendanceService = attendanceService;
            _employeeService = employeeService;
            _securityAuditLogger = securityAuditLogger;
        }

        [HttpGet("employee/{employeeId:guid}")]
        public async Task<ActionResult<IEnumerable<AttendanceDto>>> GetByEmployee(Guid employeeId)
        {
            if (!await CanAccessEmployeeAsync(_employeeService, employeeId))
                return Forbid();

            var attendance = await _attendanceService.GetByEmployeeIdAsync(employeeId);
            return Ok(attendance);
        }

        [HttpGet("paged")]
        public async Task<ActionResult<PagedResult<AttendanceDto>>> GetPaged(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] Guid? employeeId = null,
            [FromQuery] string? status = null)
        {
            Guid? effectiveEmployeeId = employeeId;
            if (!CurrentUser.IsAdmin)
            {
                if (!CurrentUser.UserId.HasValue)
                    return Unauthorized();

                var self = await _employeeService.GetByUserIdAsync(CurrentUser.UserId.Value);
                if (self == null)
                    return Forbid();

                if (employeeId.HasValue && employeeId.Value != self.Id)
                    return Forbid();

                effectiveEmployeeId = self.Id;
            }

            var result = await _attendanceService.GetPagedAsync(page, pageSize, effectiveEmployeeId, status);
            return Ok(result);
        }

        [HttpGet("today/{employeeId:guid}")]
        public async Task<ActionResult<AttendanceDto?>> GetToday(Guid employeeId)
        {
            if (!await CanAccessEmployeeAsync(_employeeService, employeeId))
                return Forbid();

            var today = await _attendanceService.GetTodayByEmployeeIdAsync(employeeId);
            return Ok(today);
        }

        [HttpGet("export")]
        public async Task<IActionResult> ExportCsv([FromQuery] Guid? employeeId = null)
        {
            IEnumerable<AttendanceDto> records;
            Dictionary<Guid, string> employeeNames;

            if (CurrentUser.IsAdmin)
            {
                var employees = await _employeeService.GetAllAsync();
                employeeNames = employees.ToDictionary(e => e.Id, e => $"{e.FirstName} {e.LastName}".Trim());

                records = employeeId.HasValue
                    ? await _attendanceService.GetByEmployeeIdAsync(employeeId.Value)
                    : await _attendanceService.GetAllAsync();
            }
            else
            {
                if (!CurrentUser.UserId.HasValue)
                    return Unauthorized();

                var self = await _employeeService.GetByUserIdAsync(CurrentUser.UserId.Value);
                if (self == null)
                    return Forbid();

                if (employeeId.HasValue && employeeId.Value != self.Id)
                    return Forbid();

                employeeNames = new Dictionary<Guid, string>
                {
                    [self.Id] = $"{self.FirstName} {self.LastName}".Trim()
                };
                records = await _attendanceService.GetByEmployeeIdAsync(self.Id);
            }

            var headers = new[] { "Employee", "Date", "CheckInTime", "CheckOutTime", "Status", "Remarks" };
            var csvBytes = CsvExporter.BuildCsv(headers, records, a => new[]
            {
                employeeNames.TryGetValue(a.EmployeeId, out var name) ? name : a.EmployeeId.ToString(),
                a.Date.ToString("yyyy-MM-dd"),
                a.CheckInTime.ToString("yyyy-MM-dd HH:mm:ss"),
                a.CheckOutTime?.ToString("yyyy-MM-dd HH:mm:ss"),
                a.Status,
                a.Remarks
            });

            await _securityAuditLogger.LogAsync(
                "Attendance",
                "CsvExported",
                CurrentUser.UserId,
                employeeId?.ToString(),
                new { recordCount = records.Count() });

            return File(csvBytes, "text/csv", $"attendance-{DateTime.UtcNow:yyyyMMdd}.csv");
        }

        [HttpPost]
        public async Task<ActionResult<AttendanceDto>> Record([FromBody] CreateAttendanceDto dto)
        {
            if (!await CanAccessEmployeeAsync(_employeeService, dto.EmployeeId))
                return Forbid();

            var result = await _attendanceService.RecordAttendanceAsync(dto, CurrentUser.IsAdmin);
            return Ok(result);
        }

        [HttpPut("{id:guid}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateAttendanceDto dto)
        {
            var existing = await _attendanceService.GetByIdAsync(id);
            if (existing == null) return NotFound();

            if (!await CanAccessEmployeeAsync(_employeeService, existing.EmployeeId))
                return Forbid();

            var result = await _attendanceService.UpdateAttendanceAsync(id, dto, CurrentUser.IsAdmin);
            if (!result) return NotFound();
            return NoContent();
        }
    }
}
