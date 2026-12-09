using System;
using EMS.Application.DTOs;
using EMS.Domain.Entities;

namespace EMS.Application.Mappings
{
    public static class EntityMappings
    {
        public static DepartmentDto ToDto(this Department entity) => new()
        {
            Id = entity.Id,
            Name = entity.Name,
            Description = entity.Description,
            IsActive = entity.IsActive
        };

        public static Department ToEntity(this CreateDepartmentDto dto) => new()
        {
            Id = Guid.NewGuid(),
            Name = dto.Name.Trim(),
            Description = dto.Description
        };

        public static void ApplyUpdate(this Department entity, UpdateDepartmentDto dto)
        {
            entity.Name = dto.Name.Trim();
            entity.Description = dto.Description;
            entity.IsActive = dto.IsActive;
            entity.UpdatedDate = DateTime.UtcNow;
        }

        public static DesignationDto ToDto(this Designation entity) => new()
        {
            Id = entity.Id,
            Name = entity.Name,
            Description = entity.Description,
            IsActive = entity.IsActive
        };

        public static Designation ToEntity(this CreateDesignationDto dto) => new()
        {
            Id = Guid.NewGuid(),
            Name = dto.Name.Trim(),
            Description = dto.Description
        };

        public static void ApplyUpdate(this Designation entity, UpdateDesignationDto dto)
        {
            entity.Name = dto.Name.Trim();
            entity.Description = dto.Description;
            entity.IsActive = dto.IsActive;
            entity.UpdatedDate = DateTime.UtcNow;
        }

        public static EmployeeDto ToDto(
            this Employee entity,
            string? departmentName = null,
            string? designationName = null,
            string? linkedUserName = null) => new()
        {
            Id = entity.Id,
            FirstName = entity.FirstName,
            LastName = entity.LastName,
            Email = entity.Email,
            Phone = entity.Phone,
            DateOfBirth = entity.DateOfBirth,
            Gender = entity.Gender,
            DateOfJoining = entity.DateOfJoining,
            DepartmentId = entity.DepartmentId,
            DesignationId = entity.DesignationId,
            ApplicationUserId = entity.ApplicationUserId,
            LinkedUserName = linkedUserName,
            HasPendingInvite = !string.IsNullOrEmpty(entity.InviteTokenHash)
                && entity.InviteTokenExpiresAt.HasValue
                && entity.InviteTokenExpiresAt.Value > DateTime.UtcNow,
            Salary = entity.Salary,
            Address = entity.Address,
            Status = entity.Status,
            IsActive = entity.IsActive,
            DepartmentName = departmentName ?? entity.Department?.Name ?? "Unknown",
            DesignationName = designationName ?? entity.Designation?.Name ?? "Unknown"
        };

        public static Employee ToEntity(this CreateEmployeeDto dto) => new()
        {
            Id = Guid.NewGuid(),
            FirstName = dto.FirstName.Trim(),
            LastName = dto.LastName.Trim(),
            Email = dto.Email.Trim(),
            Phone = dto.Phone.Trim(),
            DateOfBirth = dto.DateOfBirth,
            Gender = dto.Gender,
            DateOfJoining = dto.DateOfJoining,
            DepartmentId = dto.DepartmentId,
            DesignationId = dto.DesignationId,
            ApplicationUserId = dto.ApplicationUserId,
            Salary = dto.Salary,
            Address = dto.Address
        };

        public static void ApplyUpdate(this Employee entity, UpdateEmployeeDto dto)
        {
            entity.FirstName = dto.FirstName.Trim();
            entity.LastName = dto.LastName.Trim();
            entity.Email = dto.Email.Trim();
            entity.Phone = dto.Phone.Trim();
            entity.DateOfBirth = dto.DateOfBirth;
            entity.Gender = dto.Gender;
            entity.DateOfJoining = dto.DateOfJoining;
            entity.DepartmentId = dto.DepartmentId;
            entity.DesignationId = dto.DesignationId;
            entity.Salary = dto.Salary;
            entity.Address = dto.Address;
            entity.Status = dto.Status;
            entity.IsActive = dto.IsActive;
            entity.UpdatedDate = DateTime.UtcNow;
        }

        public static AttendanceDto ToDto(this Attendance entity) => new()
        {
            Id = entity.Id,
            EmployeeId = entity.EmployeeId,
            Date = entity.Date,
            CheckInTime = entity.CheckInTime,
            CheckOutTime = entity.CheckOutTime,
            Status = entity.Status,
            Remarks = entity.Remarks
        };

        public static LeaveRequestDto ToDto(this LeaveRequest entity, string? employeeName = null) => new()
        {
            Id = entity.Id,
            EmployeeId = entity.EmployeeId,
            EmployeeName = employeeName ?? string.Empty,
            LeaveType = entity.LeaveType,
            StartDate = entity.StartDate,
            EndDate = entity.EndDate,
            TotalDays = entity.TotalDays,
            Reason = entity.Reason,
            Status = entity.Status,
            ApprovedByUserId = entity.ApprovedByUserId,
            ApprovalDate = entity.ApprovalDate
        };
    }
}
