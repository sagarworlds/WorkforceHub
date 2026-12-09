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
    public class LeaveRequestsController : ApiControllerBase
    {
        private readonly ILeaveService _leaveService;
        private readonly IEmployeeService _employeeService;

        public LeaveRequestsController(
            ILeaveService leaveService,
            IEmployeeService employeeService,
            ICurrentUserService currentUser) : base(currentUser)
        {
            _leaveService = leaveService;
            _employeeService = employeeService;
        }

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<IEnumerable<LeaveRequestDto>>> GetAll()
        {
            var leaves = await _leaveService.GetAllAsync();
            return Ok(leaves);
        }

        [HttpGet("employee/{employeeId:guid}")]
        public async Task<ActionResult<IEnumerable<LeaveRequestDto>>> GetByEmployee(Guid employeeId)
        {
            if (!await CanAccessEmployeeAsync(_employeeService, employeeId))
                return Forbid();

            var leaves = await _leaveService.GetByEmployeeIdAsync(employeeId);
            return Ok(leaves);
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
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateStatus(Guid id, [FromBody] UpdateLeaveStatusDto dto)
        {
            if (!CurrentUser.UserId.HasValue)
                return Unauthorized();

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
