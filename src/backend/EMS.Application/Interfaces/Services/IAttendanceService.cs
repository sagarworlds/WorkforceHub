using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EMS.Application.DTOs;

namespace EMS.Application.Interfaces.Services
{
    public interface IAttendanceService
    {
        Task<IEnumerable<AttendanceDto>> GetAllAsync(Guid? departmentId = null);
        Task<PagedResult<AttendanceDto>> GetPagedAsync(int page, int pageSize, Guid? employeeId = null, string? status = null, Guid? departmentId = null);
        Task<AttendanceDto?> GetTodayByEmployeeIdAsync(Guid employeeId);
        Task<AttendanceDto?> GetByIdAsync(Guid id);
        Task<IEnumerable<AttendanceDto>> GetByEmployeeIdAsync(Guid employeeId);
        Task<AttendanceDto> RecordAttendanceAsync(CreateAttendanceDto dto, bool isAdmin = false);
        Task<bool> UpdateAttendanceAsync(Guid id, UpdateAttendanceDto dto, bool isAdmin = false);
        Task<IEnumerable<MonthlyTimesheetRowDto>> GetMonthlyTimesheetAsync(int year, int month, Guid? departmentId = null);
    }
}
