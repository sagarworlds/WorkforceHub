using System;
using System.Collections.Generic;
using System.Threading.Channels;
using System.Threading.Tasks;
using EMS.Application.DTOs;

namespace EMS.Application.Interfaces.Services
{
    public interface IRealtimeNotificationService
    {
        Task PublishAsync(
            NotificationEventDto notification,
            Guid? targetUserId = null,
            Guid? targetDepartmentId = null,
            bool notifyManagersAndAdmins = false,
            Guid? organizationId = null);

        IReadOnlyList<NotificationEventDto> GetRecent(
            Guid userId,
            string role,
            Guid? departmentId,
            int limit = 15,
            Guid? organizationId = null);

        NotificationSubscription Subscribe(Guid userId, string role, Guid? departmentId, Guid? organizationId = null);
    }

    public sealed class NotificationSubscription : IDisposable
    {
        private readonly Action _unsubscribe;

        public NotificationSubscription(ChannelReader<NotificationEventDto> reader, Action unsubscribe)
        {
            Reader = reader;
            _unsubscribe = unsubscribe;
        }

        public ChannelReader<NotificationEventDto> Reader { get; }

        public void Dispose() => _unsubscribe();
    }
}
