using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EMS.Application.DTOs;

namespace EMS.Application.Interfaces.Services
{
    public interface IAuditLogService
    {
        Task<IEnumerable<AuditLogDto>> GetLogsAsync(
            string? tableName = null,
            string? action = null,
            Guid? userId = null,
            int limit = 200);
    }
}
