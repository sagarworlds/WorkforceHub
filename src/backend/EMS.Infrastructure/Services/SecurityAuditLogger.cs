using System;
using System.Text.Json;
using System.Threading.Tasks;
using EMS.Application.Interfaces;
using EMS.Application.Interfaces.Services;
using EMS.Domain.Entities;
using EMS.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace EMS.Infrastructure.Services
{
    public class SecurityAuditLogger : ISecurityAuditLogger
    {
        private readonly ApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly ILogger<SecurityAuditLogger> _logger;

        public SecurityAuditLogger(
            ApplicationDbContext context,
            ICurrentUserService currentUser,
            ILogger<SecurityAuditLogger> logger)
        {
            _context = context;
            _currentUser = currentUser;
            _logger = logger;
        }

        public async Task LogAsync(
            string tableName,
            string action,
            Guid? userId = null,
            string? recordId = null,
            object? details = null)
        {
            var effectiveUserId = userId ?? _currentUser.UserId;
            var ipAddress = _currentUser.IpAddress;
            var serializedDetails = details != null ? JsonSerializer.Serialize(details) : null;

            _context.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                UserId = effectiveUserId,
                TableName = tableName,
                Action = action,
                RecordId = recordId,
                NewValue = serializedDetails,
                IpAddress = ipAddress,
                Timestamp = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();

            _logger.LogInformation(
                "SecurityEvent {TableName}:{Action} User={UserId} Record={RecordId} IP={IpAddress}",
                tableName,
                action,
                effectiveUserId,
                recordId,
                ipAddress);
        }
    }
}
