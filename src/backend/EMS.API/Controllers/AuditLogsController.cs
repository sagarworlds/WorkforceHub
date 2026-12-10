using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EMS.API.Controllers
{
    [Authorize(Roles = "Admin")]
    [ApiController]
    [Route("api/[controller]")]
    public class AuditLogsController : ControllerBase
    {
        private readonly IAuditLogService _auditLogService;

        public AuditLogsController(IAuditLogService auditLogService)
        {
            _auditLogService = auditLogService;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<AuditLogDto>>> GetAll(
            [FromQuery] string? tableName = null,
            [FromQuery] string? action = null,
            [FromQuery] Guid? userId = null,
            [FromQuery] int limit = 200)
        {
            var logs = await _auditLogService.GetLogsAsync(tableName, action, userId, limit);
            return Ok(logs);
        }

        [HttpGet("paged")]
        public async Task<ActionResult<PagedResult<AuditLogDto>>> GetPaged(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 15,
            [FromQuery] string? tableName = null,
            [FromQuery] string? action = null,
            [FromQuery] Guid? userId = null,
            [FromQuery] string? search = null)
        {
            var result = await _auditLogService.GetPagedAsync(page, pageSize, tableName, action, userId, search);
            return Ok(result);
        }
    }
}
