using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EMS.Application.DTOs;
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

        public AttendanceController(
            IAttendanceService attendanceService,
            IEmployeeService employeeService,
            ICurrentUserService currentUser) : base(currentUser)
        {
            _attendanceService = attendanceService;
            _employeeService = employeeService;
        }

        [HttpGet("employee/{employeeId:guid}")]
        public async Task<ActionResult<IEnumerable<AttendanceDto>>> GetByEmployee(Guid employeeId)
        {
            if (!await CanAccessEmployeeAsync(_employeeService, employeeId))
                return Forbid();

            var attendance = await _attendanceService.GetByEmployeeIdAsync(employeeId);
            return Ok(attendance);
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
