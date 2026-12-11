using System;
using System.Threading.Tasks;

namespace EMS.Application.Interfaces.Services
{
    public interface ISecurityAuditLogger
    {
        Task LogAsync(
            string tableName,
            string action,
            Guid? userId = null,
            string? recordId = null,
            object? details = null,
            Guid? organizationId = null);
    }
}
