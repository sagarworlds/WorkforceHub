using System;
using System.Linq;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Interfaces;
using EMS.Application.Interfaces.Services;
using EMS.Domain.Entities;

namespace EMS.Application.Services
{
    public class DashboardService : IDashboardService
    {
        private readonly IGenericRepository<Employee> _employeeRepository;
        private readonly IGenericRepository<Department> _departmentRepository;
        private readonly IGenericRepository<LeaveRequest> _leaveRepository;
        private readonly IGenericRepository<Attendance> _attendanceRepository;

        public DashboardService(
            IGenericRepository<Employee> employeeRepository,
            IGenericRepository<Department> departmentRepository,
            IGenericRepository<LeaveRequest> leaveRepository,
            IGenericRepository<Attendance> attendanceRepository)
        {
            _employeeRepository = employeeRepository;
            _departmentRepository = departmentRepository;
            _leaveRepository = leaveRepository;
            _attendanceRepository = attendanceRepository;
        }

        public async Task<DashboardSummaryDto> GetSummaryAsync(Guid userId, bool isAdmin, bool isManager = false)
        {
            var departments = await _departmentRepository.GetAllAsync();
            var selfEmployee = (await _employeeRepository.FindAsync(e => e.ApplicationUserId == userId)).FirstOrDefault();

            string? todayStatus = null;
            if (selfEmployee != null)
            {
                var today = DateTime.Now.Date;
                var attendances = await _attendanceRepository.FindAsync(a => a.EmployeeId == selfEmployee.Id);
                todayStatus = attendances.FirstOrDefault(a => a.Date.Date == today)?.Status;
            }

            if (isAdmin)
            {
                var employees = await _employeeRepository.GetAllAsync();
                var pendingLeaves = await _leaveRepository.FindAsync(l => l.Status == "Pending");

                return new DashboardSummaryDto
                {
                    EmployeeCount = employees.Count(),
                    DepartmentCount = departments.Count(),
                    PendingLeavesCount = pendingLeaves.Count(),
                    HasLinkedProfile = selfEmployee != null,
                    TodayAttendanceStatus = todayStatus
                };
            }

            if (isManager && selfEmployee != null)
            {
                var deptEmployees = (await _employeeRepository.FindAsync(e => e.DepartmentId == selfEmployee.DepartmentId)).ToList();
                var deptEmployeeIds = deptEmployees.Select(e => e.Id).ToHashSet();
                var deptPendingLeaves = await _leaveRepository.FindAsync(l =>
                    l.Status == "Pending" && deptEmployeeIds.Contains(l.EmployeeId));

                return new DashboardSummaryDto
                {
                    EmployeeCount = deptEmployees.Count,
                    DepartmentCount = departments.Count(),
                    PendingLeavesCount = deptPendingLeaves.Count(),
                    HasLinkedProfile = true,
                    TodayAttendanceStatus = todayStatus
                };
            }

            var myPendingCount = 0;
            if (selfEmployee != null)
            {
                var myPending = await _leaveRepository.FindAsync(l =>
                    l.EmployeeId == selfEmployee.Id && l.Status == "Pending");
                myPendingCount = myPending.Count();
            }

            return new DashboardSummaryDto
            {
                EmployeeCount = null,
                DepartmentCount = departments.Count(),
                PendingLeavesCount = myPendingCount,
                HasLinkedProfile = selfEmployee != null,
                TodayAttendanceStatus = todayStatus
            };
        }
    }
}
