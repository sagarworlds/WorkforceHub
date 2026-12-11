using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Channels;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Interfaces.Services;
using EMS.Domain.Entities;

namespace EMS.Infrastructure.Services
{
    public class RealtimeNotificationService : IRealtimeNotificationService
    {
        private const int MaxRecentHistory = 50;

        private readonly ConcurrentDictionary<Guid, Subscriber> _subscribers = new();
        private readonly ConcurrentQueue<StoredNotification> _recent = new();

        public Task PublishAsync(
            NotificationEventDto notification,
            Guid? targetUserId = null,
            Guid? targetDepartmentId = null,
            bool notifyManagersAndAdmins = false,
            Guid? organizationId = null)
        {
            var effectiveOrgId = organizationId ?? SystemOrganizationIds.DefaultOrganizationId;
            var entry = new StoredNotification(
                notification,
                effectiveOrgId,
                targetUserId,
                targetDepartmentId,
                notifyManagersAndAdmins);

            _recent.Enqueue(entry);
            while (_recent.Count > MaxRecentHistory && _recent.TryDequeue(out _))
            {
            }

            foreach (var subscriber in _subscribers.Values)
            {
                if (IsVisibleTo(entry, subscriber.OrganizationId, subscriber.UserId, subscriber.Role, subscriber.DepartmentId))
                {
                    subscriber.Channel.Writer.TryWrite(notification);
                }
            }

            return Task.CompletedTask;
        }

        public IReadOnlyList<NotificationEventDto> GetRecent(
            Guid userId,
            string role,
            Guid? departmentId,
            int limit = 15,
            Guid? organizationId = null)
        {
            var effectiveOrgId = organizationId ?? SystemOrganizationIds.DefaultOrganizationId;
            var clamped = Math.Clamp(limit, 1, 50);
            return _recent
                .Reverse()
                .Where(entry => IsVisibleTo(entry, effectiveOrgId, userId, role, departmentId))
                .Take(clamped)
                .Select(entry => entry.Notification)
                .ToList();
        }

        public NotificationSubscription Subscribe(Guid userId, string role, Guid? departmentId, Guid? organizationId = null)
        {
            var id = Guid.NewGuid();
            var effectiveOrgId = organizationId ?? SystemOrganizationIds.DefaultOrganizationId;
            var channel = Channel.CreateBounded<NotificationEventDto>(new BoundedChannelOptions(50)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false
            });

            _subscribers[id] = new Subscriber(effectiveOrgId, userId, role, departmentId, channel);

            return new NotificationSubscription(channel.Reader, () =>
            {
                if (_subscribers.TryRemove(id, out var removed))
                {
                    removed.Channel.Writer.TryComplete();
                }
            });
        }

        private static bool IsVisibleTo(
            StoredNotification entry,
            Guid subscriberOrganizationId,
            Guid userId,
            string role,
            Guid? departmentId)
        {
            if (entry.OrganizationId != subscriberOrganizationId)
            {
                return false;
            }

            if (entry.TargetUserId.HasValue)
            {
                return entry.TargetUserId.Value == userId;
            }

            if (!entry.NotifyManagersAndAdmins)
            {
                return false;
            }

            if (string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (string.Equals(role, "Manager", StringComparison.OrdinalIgnoreCase))
            {
                return !entry.TargetDepartmentId.HasValue ||
                       (departmentId.HasValue && entry.TargetDepartmentId.Value == departmentId.Value);
            }

            return false;
        }

        private sealed record Subscriber(
            Guid OrganizationId,
            Guid UserId,
            string Role,
            Guid? DepartmentId,
            Channel<NotificationEventDto> Channel);

        private sealed record StoredNotification(
            NotificationEventDto Notification,
            Guid OrganizationId,
            Guid? TargetUserId,
            Guid? TargetDepartmentId,
            bool NotifyManagersAndAdmins);
    }
}
