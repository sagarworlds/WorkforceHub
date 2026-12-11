using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EMS.Application.DTOs;

namespace EMS.Application.Interfaces.Services
{
    public interface IEmployeeService
    {
        Task<IEnumerable<EmployeeDto>> GetAllAsync(Guid? departmentId = null);
        Task<PagedResult<EmployeeDto>> GetPagedAsync(int page, int pageSize, string? search = null, string? linked = null, Guid? departmentId = null);
        Task<EmployeeDto?> GetByIdAsync(Guid id);
        Task<EmployeeDto?> GetByUserIdAsync(Guid userId);
        Task<EmployeeDto> CreateAsync(CreateEmployeeDto dto);
        Task<EmployeeInviteDto> GenerateInviteAsync(Guid employeeId);
        Task<bool> UpdateAsync(Guid id, UpdateEmployeeDto dto);
        Task<bool> DeleteAsync(Guid id);
    }
}
