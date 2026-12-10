using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EMS.Application.DTOs;

namespace EMS.Application.Interfaces.Services
{
    public interface ILeaveService
    {
        Task<IEnumerable<LeaveRequestDto>> GetAllAsync();
        Task<PagedResult<LeaveRequestDto>> GetPagedAsync(int page, int pageSize, Guid? employeeId = null, string? status = null, string? search = null);
        Task<LeaveRequestDto?> GetByIdAsync(Guid id);
        Task<IEnumerable<LeaveRequestDto>> GetByEmployeeIdAsync(Guid employeeId);
        Task<IEnumerable<LeaveBalanceDto>> GetBalancesAsync(Guid employeeId, int? year = null);
        Task<int> GetPendingCountAsync();
        Task<LeaveRequestDto> ApplyLeaveAsync(CreateLeaveRequestDto dto);
        Task<bool> UpdateLeaveStatusAsync(Guid id, string status, Guid approvedByUserId);
        Task<bool> DeleteLeaveRequestAsync(Guid id, bool isAdmin = false);
    }
}
