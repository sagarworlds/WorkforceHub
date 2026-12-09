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
    public class LeaveService : ILeaveService
    {
        private readonly IGenericRepository<LeaveRequest> _repository;
        private readonly IGenericRepository<Employee> _employeeRepository;

        public LeaveService(
            IGenericRepository<LeaveRequest> repository,
            IGenericRepository<Employee> employeeRepository)
        {
            _repository = repository;
            _employeeRepository = employeeRepository;
        }

        public async Task<IEnumerable<LeaveRequestDto>> GetAllAsync()
        {
            var leaves = (await _repository.GetAllAsync()).OrderByDescending(l => l.StartDate).ToList();
            var employees = (await _employeeRepository.GetAllAsync())
                .ToDictionary(e => e.Id, e => $"{e.FirstName} {e.LastName}".Trim());

            return leaves.Select(l =>
            {
                employees.TryGetValue(l.EmployeeId, out var empName);
                return l.ToDto(empName);
            }).ToList();
        }

        public async Task<LeaveRequestDto?> GetByIdAsync(Guid id)
        {
            var leave = await _repository.GetByIdAsync(id);
            if (leave == null) return null;

            var employee = await _employeeRepository.GetByIdAsync(leave.EmployeeId);
            var empName = employee != null ? $"{employee.FirstName} {employee.LastName}".Trim() : string.Empty;
            return leave.ToDto(empName);
        }

        public async Task<IEnumerable<LeaveRequestDto>> GetByEmployeeIdAsync(Guid employeeId)
        {
            var filtered = (await _repository.FindAsync(l => l.EmployeeId == employeeId))
                .OrderByDescending(l => l.StartDate)
                .ToList();
            var employee = await _employeeRepository.GetByIdAsync(employeeId);
            var empName = employee != null ? $"{employee.FirstName} {employee.LastName}".Trim() : string.Empty;

            return filtered.Select(l => l.ToDto(empName)).ToList();
        }

        public async Task<int> GetPendingCountAsync()
        {
            var pending = await _repository.FindAsync(l => l.Status == "Pending");
            return pending.Count();
        }

        public async Task<LeaveRequestDto> ApplyLeaveAsync(CreateLeaveRequestDto dto)
        {
            var employee = await _employeeRepository.GetByIdAsync(dto.EmployeeId);
            if (employee == null)
                throw new NotFoundException($"Employee '{dto.EmployeeId}' not found.");

            var startDate = dto.StartDate.Date;
            var endDate = dto.EndDate.Date;
            if (endDate < startDate)
                throw new BusinessRuleException("End date cannot be earlier than start date.");

            var existingLeaves = await _repository.FindAsync(l =>
                l.EmployeeId == dto.EmployeeId && l.Status != "Rejected");

            var hasOverlap = existingLeaves.Any(l =>
                l.StartDate.Date <= endDate && l.EndDate.Date >= startDate);
            if (hasOverlap)
                throw new ConflictException("A pending or approved leave request already overlaps with these dates.");

            var calculatedDays = (decimal)((endDate - startDate).TotalDays + 1);

            var leave = new LeaveRequest
            {
                Id = Guid.NewGuid(),
                EmployeeId = dto.EmployeeId,
                LeaveType = dto.LeaveType.Trim(),
                StartDate = startDate,
                EndDate = endDate,
                TotalDays = calculatedDays,
                Reason = dto.Reason.Trim(),
                Status = "Pending",
                CreatedDate = DateTime.UtcNow
            };

            await _repository.AddAsync(leave);
            await _repository.SaveChangesAsync();
            return leave.ToDto($"{employee.FirstName} {employee.LastName}".Trim());
        }

        public async Task<bool> UpdateLeaveStatusAsync(Guid id, string status, Guid approvedByUserId)
        {
            if (status != "Approved" && status != "Rejected")
                throw new BusinessRuleException("Status must be either 'Approved' or 'Rejected'.");

            var leave = await _repository.GetByIdAsync(id);
            if (leave == null) return false;

            if (leave.Status != "Pending")
                throw new ConflictException($"Leave request is already '{leave.Status}' and cannot be updated.");

            leave.Status = status;
            leave.ApprovedByUserId = approvedByUserId;
            leave.ApprovalDate = DateTime.UtcNow;
            leave.UpdatedDate = DateTime.UtcNow;
            _repository.Update(leave);
            await _repository.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DeleteLeaveRequestAsync(Guid id, bool isAdmin = false)
        {
            var leave = await _repository.GetByIdAsync(id);
            if (leave == null) return false;

            if (!isAdmin && leave.Status != "Pending")
                throw new ForbiddenAccessException("Only pending leave requests can be cancelled.");

            _repository.Delete(leave);
            await _repository.SaveChangesAsync();
            return true;
        }
    }
}
