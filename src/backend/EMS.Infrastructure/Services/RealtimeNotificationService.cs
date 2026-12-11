using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Channels;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Interfaces.Services;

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
            bool notifyManagersAndAdmins = false)
        {
            var entry = new StoredNotification(notification, targetUserId, targetDepartmentId, notifyManagersAndAdmins);
            _recent.Enqueue(entry);
            while (_recent.Count > MaxRecentHistory && _recent.TryDequeue(out _))
            {
            }

            foreach (var subscriber in _subscribers.Values)
            {
                if (IsVisibleTo(entry, subscriber.UserId, subscriber.Role, subscriber.DepartmentId))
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
            int limit = 15)
        {
            var clamped = Math.Clamp(limit, 1, 50);
            return _recent
                .Reverse()
                .Where(entry => IsVisibleTo(entry, userId, role, departmentId))
                .Take(clamped)
                .Select(entry => entry.Notification)
                .ToList();
        }

        public NotificationSubscription Subscribe(Guid userId, string role, Guid? departmentId)
        {
            var id = Guid.NewGuid();
            var channel = Channel.CreateBounded<NotificationEventDto>(new BoundedChannelOptions(50)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false
            });

            _subscribers[id] = new Subscriber(userId, role, departmentId, channel);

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
            Guid userId,
            string role,
            Guid? departmentId)
        {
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
            Guid UserId,
            string Role,
            Guid? DepartmentId,
            Channel<NotificationEventDto> Channel);

        private sealed record StoredNotification(
            NotificationEventDto Notification,
            Guid? TargetUserId,
            Guid? TargetDepartmentId,
            bool NotifyManagersAndAdmins);
    }
}
