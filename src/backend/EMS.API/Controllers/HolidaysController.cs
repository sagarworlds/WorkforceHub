using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EMS.API.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class HolidaysController : ControllerBase
    {
        private readonly IHolidayService _holidayService;

        public HolidaysController(IHolidayService holidayService)
        {
            _holidayService = holidayService;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<HolidayDto>>> GetAll([FromQuery] int? year = null)
        {
            var holidays = await _holidayService.GetAllAsync(year);
            return Ok(holidays);
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<HolidayDto>> Create([FromBody] CreateHolidayDto dto)
        {
            var created = await _holidayService.CreateAsync(dto);
            return CreatedAtAction(nameof(GetAll), new { year = created.Date.Year }, created);
        }

        [HttpDelete("{id:guid}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var deleted = await _holidayService.DeleteAsync(id);
            if (!deleted) return NotFound();
            return NoContent();
        }
    }
}
