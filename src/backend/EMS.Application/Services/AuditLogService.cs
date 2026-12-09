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
            var targetTable = string.IsNullOrWhiteSpace(tableName) ? null : tableName.Trim().ToLowerInvariant();
            var targetAction = string.IsNullOrWhiteSpace(action) ? null : action.Trim().ToLowerInvariant();

            var filteredLogs = await _auditRepository.QueryAsync(q =>
            {
                if (targetTable != null)
                    q = q.Where(l => l.TableName.ToLower() == targetTable);

                if (targetAction != null)
                    q = q.Where(l => l.Action.ToLower() == targetAction);

                if (userId.HasValue)
                    q = q.Where(l => l.UserId == userId.Value);

                return q.OrderByDescending(l => l.Timestamp).Take(clampedLimit);
            });

            var userIds = filteredLogs
                .Where(l => l.UserId.HasValue)
                .Select(l => l.UserId!.Value)
                .Distinct()
                .ToList();

            var users = userIds.Count > 0
                ? (await _userRepository.FindAsync(u => userIds.Contains(u.Id)))
                    .ToDictionary(u => u.Id, u => u.UserName)
                : new Dictionary<Guid, string>();

            return filteredLogs.Select(l =>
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
            }).ToList();
        }
    }
}
