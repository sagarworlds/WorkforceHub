using System;

namespace EMS.Domain.Entities
{
    public interface ITenantScoped
    {
        Guid OrganizationId { get; set; }
    }

    public static class SystemOrganizationIds
    {
        public static readonly Guid DefaultOrganizationId = Guid.Parse("00000000-0000-0000-0000-000000000010");
        public const string DefaultOrganizationName = "Default Organization";
        public const string DefaultOrganizationSlug = "default";
    }
}
