using System;
using System.Threading.Tasks;
using EMS.Application.Interfaces;
using EMS.Application.Interfaces.Services;
using Microsoft.AspNetCore.Mvc;

namespace EMS.API.Controllers
{
    public abstract class ApiControllerBase : ControllerBase
    {
        protected ICurrentUserService CurrentUser { get; }

        protected ApiControllerBase(ICurrentUserService currentUser)
        {
            CurrentUser = currentUser;
        }

        protected async Task<bool> CanAccessEmployeeAsync(IEmployeeService employeeService, Guid targetEmployeeId)
        {
            if (CurrentUser.IsAdmin) return true;
            if (!CurrentUser.UserId.HasValue) return false;

            var self = await employeeService.GetByUserIdAsync(CurrentUser.UserId.Value);
            return self != null && self.Id == targetEmployeeId;
        }
    }
}
