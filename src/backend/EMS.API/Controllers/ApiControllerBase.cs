using System;
using System.Threading.Tasks;
using EMS.Application.DTOs;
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

        protected async Task<bool> CanViewOrReviewEmployeeAsync(IEmployeeService employeeService, Guid targetEmployeeId)
        {
            if (CurrentUser.IsAdmin) return true;
            if (!CurrentUser.UserId.HasValue) return false;

            var self = await employeeService.GetByUserIdAsync(CurrentUser.UserId.Value);
            if (self == null) return false;
            if (self.Id == targetEmployeeId) return true;

            if (!CurrentUser.IsManager) return false;

            var target = await employeeService.GetByIdAsync(targetEmployeeId);
            return target != null && target.DepartmentId == self.DepartmentId;
        }

        protected async Task<(bool Allowed, Guid? EffectiveEmployeeId, Guid? DepartmentId, EmployeeDto? Self)> ResolveTeamScopeAsync(
            IEmployeeService employeeService,
            Guid? requestedEmployeeId)
        {
            if (CurrentUser.IsAdmin)
            {
                return (true, requestedEmployeeId, null, null);
            }

            if (!CurrentUser.UserId.HasValue)
            {
                return (false, null, null, null);
            }

            var self = await employeeService.GetByUserIdAsync(CurrentUser.UserId.Value);
            if (self == null)
            {
                return (false, null, null, null);
            }

            if (CurrentUser.IsManager)
            {
                if (requestedEmployeeId.HasValue)
                {
                    var target = await employeeService.GetByIdAsync(requestedEmployeeId.Value);
                    if (target == null || target.DepartmentId != self.DepartmentId)
                    {
                        return (false, null, null, self);
                    }
                }

                return (true, requestedEmployeeId, self.DepartmentId, self);
            }

            if (requestedEmployeeId.HasValue && requestedEmployeeId.Value != self.Id)
            {
                return (false, null, null, self);
            }

            return (true, self.Id, null, self);
        }
    }
}
