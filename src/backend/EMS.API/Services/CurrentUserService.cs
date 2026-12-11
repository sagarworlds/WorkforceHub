using System;
using System.Security.Claims;
using EMS.Application.Interfaces;
using Microsoft.AspNetCore.Http;

namespace EMS.API.Services
{
    public class CurrentUserService : ICurrentUserService
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public CurrentUserService(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public Guid? UserId
        {
            get
            {
                var claimValue = _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier);
                return Guid.TryParse(claimValue, out var userId) ? userId : null;
            }
        }

        public Guid? OrganizationId
        {
            get
            {
                var claimValue = _httpContextAccessor.HttpContext?.User?.FindFirstValue("org");
                return Guid.TryParse(claimValue, out var orgId) ? orgId : null;
            }
        }

        public string? Role => _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.Role);

        public string? IpAddress => _httpContextAccessor.HttpContext?.Connection?.RemoteIpAddress?.ToString();

        public bool IsAdmin => _httpContextAccessor.HttpContext?.User?.IsInRole("Admin") ?? false;

        public bool IsManager => _httpContextAccessor.HttpContext?.User?.IsInRole("Manager") ?? false;
    }
}
