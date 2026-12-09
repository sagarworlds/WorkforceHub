using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EMS.Application.DTOs;

namespace EMS.Application.Interfaces.Services
{
    public interface IAttendanceService
    {
        Task<IEnumerable<AttendanceDto>> GetAllAsync();
        Task<AttendanceDto?> GetByIdAsync(Guid id);
        Task<IEnumerable<AttendanceDto>> GetByEmployeeIdAsync(Guid employeeId);
        Task<AttendanceDto> RecordAttendanceAsync(CreateAttendanceDto dto, bool isAdmin = false);
        Task<bool> UpdateAttendanceAsync(Guid id, UpdateAttendanceDto dto, bool isAdmin = false);
    }
}
