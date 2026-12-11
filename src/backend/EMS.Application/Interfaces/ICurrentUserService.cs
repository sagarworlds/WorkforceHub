using System;

namespace EMS.Application.Interfaces
{
    public interface ICurrentUserService
    {
        Guid? UserId { get; }
        Guid? OrganizationId { get; }
        string? Role { get; }
        string? IpAddress { get; }
        bool IsAdmin { get; }
        bool IsManager { get; }
    }
}
