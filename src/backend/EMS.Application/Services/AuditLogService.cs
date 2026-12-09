using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Interfaces;
using EMS.Application.Interfaces.Services;
using EMS.Domain.Entities;

namespace EMS.Application.Services
{
    public class AuditLogService : IAuditLogService
    {
        private readonly IGenericRepository<AuditLog> _auditRepository;
        private readonly IGenericRepository<ApplicationUser> _userRepository;

        public AuditLogService(
            IGenericRepository<AuditLog> auditRepository,
            IGenericRepository<ApplicationUser> userRepository)
        {
            _auditRepository = auditRepository;
            _userRepository = userRepository;
        }

        public async Task<IEnumerable<AuditLogDto>> GetLogsAsync(
            string? tableName = null,
            string? action = null,
            Guid? userId = null,
            int limit = 200)
        {
            var clampedLimit = Math.Clamp(limit, 1, 500);
            var logs = await _auditRepository.GetAllAsync();
            var users = (await _userRepository.GetAllAsync()).ToDictionary(u => u.Id, u => u.UserName);

            var query = logs.AsEnumerable();

            if (!string.IsNullOrWhiteSpace(tableName))
            {
                var targetTable = tableName.Trim();
                query = query.Where(l => l.TableName.Equals(targetTable, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(action))
            {
                var targetAction = action.Trim();
                query = query.Where(l => l.Action.Equals(targetAction, StringComparison.OrdinalIgnoreCase));
            }

            if (userId.HasValue)
            {
                query = query.Where(l => l.UserId == userId.Value);
            }

            return query
                .OrderByDescending(l => l.Timestamp)
                .Take(clampedLimit)
                .Select(l =>
                {
                    var userName = "System";
                    if (l.UserId.HasValue)
                    {
                        userName = users.TryGetValue(l.UserId.Value, out var name) ? name : l.UserId.Value.ToString();
                    }

                    return new AuditLogDto
                    {
                        Id = l.Id,
                        UserId = l.UserId,
                        UserName = userName,
                        Action = l.Action,
                        TableName = l.TableName,
                        RecordId = l.RecordId,
                        OldValue = l.OldValue,
                        NewValue = l.NewValue,
                        Timestamp = l.Timestamp,
                        IpAddress = l.IpAddress
                    };
                })
                .ToList();
        }
    }
}
