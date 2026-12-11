using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Exceptions;
using EMS.Application.Interfaces;
using EMS.Application.Interfaces.Services;
using EMS.Application.Mappings;
using EMS.Domain.Entities;

namespace EMS.Application.Services
{
    public class AttendanceService : IAttendanceService
    {
        private static readonly TimeSpan LateCutoff = new(9, 15, 0);

        private readonly IGenericRepository<Attendance> _repository;
        private readonly IGenericRepository<Employee> _employeeRepository;

        public AttendanceService(
            IGenericRepository<Attendance> repository,
            IGenericRepository<Employee> employeeRepository)
        {
            _repository = repository;
            _employeeRepository = employeeRepository;
        }

        public async Task<IEnumerable<AttendanceDto>> GetAllAsync(Guid? departmentId = null)
        {
            var all = await _repository.QueryAsync(q =>
            {
                if (departmentId.HasValue)
                    q = q.Where(a => a.Employee.DepartmentId == departmentId.Value);

                return q.OrderByDescending(a => a.Date);
            });

            return all.Select(a => a.ToDto()).ToList();
        }

        public async Task<PagedResult<AttendanceDto>> GetPagedAsync(
            int page,
            int pageSize,
            Guid? employeeId = null,
            string? status = null,
            Guid? departmentId = null)
        {
            var statusFilter = string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToLowerInvariant();

            var (items, totalCount) = await _repository.GetPagedAsync(
                page,
                pageSize,
                q =>
                {
                    if (employeeId.HasValue)
                        q = q.Where(a => a.EmployeeId == employeeId.Value);

                    if (departmentId.HasValue)
                        q = q.Where(a => a.Employee.DepartmentId == departmentId.Value);

                    if (statusFilter != null)
                        q = q.Where(a => a.Status.ToLower() == statusFilter);

                    return q;
                },
                q => q.OrderByDescending(a => a.Date).ThenByDescending(a => a.CheckInTime));

            return new PagedResult<AttendanceDto>
            {
                Items = items.Select(a => a.ToDto()).ToList(),
                TotalCount = totalCount,
                Page = Math.Max(1, page),
                PageSize = Math.Clamp(pageSize, 1, 100)
            };
        }

        public async Task<AttendanceDto?> GetTodayByEmployeeIdAsync(Guid employeeId)
        {
            var today = DateTime.Now.Date;
            var matches = await _repository.QueryAsync(q =>
                q.Where(a => a.EmployeeId == employeeId && a.Date >= today && a.Date < today.AddDays(1))
                 .OrderByDescending(a => a.CheckInTime)
                 .Take(1));

            return matches.FirstOrDefault()?.ToDto();
        }

        public async Task<AttendanceDto?> GetByIdAsync(Guid id)
        {
            var attendance = await _repository.GetByIdAsync(id);
            return attendance?.ToDto();
        }

        public async Task<IEnumerable<AttendanceDto>> GetByEmployeeIdAsync(Guid employeeId)
        {
            var filtered = await _repository.FindAsync(a => a.EmployeeId == employeeId);
            return filtered
                .OrderByDescending(a => a.Date)
                .Select(a => a.ToDto())
                .ToList();
        }

        public async Task<AttendanceDto> RecordAttendanceAsync(CreateAttendanceDto dto, bool isAdmin = false)
        {
            var employee = await _employeeRepository.GetByIdAsync(dto.EmployeeId);
            if (employee == null)
                throw new NotFoundException($"Employee '{dto.EmployeeId}' not found.");

            if (!employee.IsActive || !string.Equals(employee.Status, "Active", StringComparison.OrdinalIgnoreCase))
                throw new ForbiddenAccessException("Inactive employees cannot record attendance.");

            var nowUtc = DateTime.UtcNow;
            var effectiveCheckIn = isAdmin && dto.CheckInTime != default ? dto.CheckInTime : nowUtc;
            var effectiveDate = isAdmin && dto.Date != default ? dto.Date.ToLocalTime().Date : effectiveCheckIn.ToLocalTime().Date;

            var existingForEmployee = await _repository.FindAsync(a => a.EmployeeId == dto.EmployeeId);
            if (existingForEmployee.Any(a => a.Date.Date == effectiveDate))
                throw new ConflictException("Attendance has already been recorded for this date.");

            var computedStatus = effectiveCheckIn.ToLocalTime().TimeOfDay > LateCutoff ? "Late" : "Present";
            var effectiveStatus = isAdmin && !string.IsNullOrWhiteSpace(dto.Status)
                ? dto.Status
                : computedStatus;

            var attendance = new Attendance
            {
                Id = Guid.NewGuid(),
                EmployeeId = dto.EmployeeId,
                Date = effectiveDate,
                CheckInTime = effectiveCheckIn,
                Status = effectiveStatus,
                Remarks = dto.Remarks,
                CreatedDate = nowUtc
            };

            await _repository.AddAsync(attendance);
            await _repository.SaveChangesAsync();
            return attendance.ToDto();
        }

        public async Task<bool> UpdateAttendanceAsync(Guid id, UpdateAttendanceDto dto, bool isAdmin = false)
        {
            var attendance = await _repository.GetByIdAsync(id);
            if (attendance == null) return false;

            if (!isAdmin)
            {
                var employee = await _employeeRepository.GetByIdAsync(attendance.EmployeeId);
                if (employee == null || !employee.IsActive || !string.Equals(employee.Status, "Active", StringComparison.OrdinalIgnoreCase))
                    throw new ForbiddenAccessException("Inactive employees cannot modify attendance.");
            }

            if (!isAdmin && attendance.CheckOutTime.HasValue)
                throw new ConflictException("Shift has already been checked out.");

            var checkOutTime = isAdmin
                ? (dto.CheckOutTime ?? attendance.CheckOutTime)
                : DateTime.UtcNow;
            if (checkOutTime.HasValue && checkOutTime.Value < attendance.CheckInTime)
                throw new BusinessRuleException("Check-out time cannot be earlier than check-in time.");

            attendance.CheckOutTime = checkOutTime;
            attendance.Remarks = dto.Remarks ?? attendance.Remarks;

            if (isAdmin && !string.IsNullOrWhiteSpace(dto.Status))
            {
                attendance.Status = dto.Status;
            }

            _repository.Update(attendance);
            await _repository.SaveChangesAsync();
            return true;
        }
    }
}
