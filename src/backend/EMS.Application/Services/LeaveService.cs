using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Exceptions;
using EMS.Application.Helpers;
using EMS.Application.Interfaces;
using EMS.Application.Interfaces.Services;
using EMS.Application.Mappings;
using EMS.Domain.Entities;

namespace EMS.Application.Services
{
    public class LeaveService : ILeaveService
    {
        private static readonly IReadOnlyDictionary<string, decimal?> AnnualAllowances =
            new Dictionary<string, decimal?>(StringComparer.OrdinalIgnoreCase)
            {
                ["Casual"] = 12m,
                ["Sick"] = 10m,
                ["Earned"] = 15m,
                ["Maternity"] = 90m,
                ["Unpaid"] = null
            };

        private readonly IGenericRepository<LeaveRequest> _repository;
        private readonly IGenericRepository<Employee> _employeeRepository;
        private readonly IEmailSender? _emailSender;
        private readonly IGenericRepository<Department>? _departmentRepository;
        private readonly IGenericRepository<CompanyHoliday>? _holidayRepository;
        private readonly IRealtimeNotificationService? _notificationService;

        public LeaveService(
            IGenericRepository<LeaveRequest> repository,
            IGenericRepository<Employee> employeeRepository,
            IEmailSender? emailSender = null,
            IGenericRepository<Department>? departmentRepository = null,
            IRealtimeNotificationService? notificationService = null,
            IGenericRepository<CompanyHoliday>? holidayRepository = null)
        {
            _repository = repository;
            _employeeRepository = employeeRepository;
            _emailSender = emailSender;
            _departmentRepository = departmentRepository;
            _notificationService = notificationService;
            _holidayRepository = holidayRepository;
        }

        public async Task<IEnumerable<LeaveRequestDto>> GetAllAsync(Guid? departmentId = null)
        {
            var leaves = (await _repository.QueryAsync(q =>
            {
                if (departmentId.HasValue)
                    q = q.Where(l => l.Employee.DepartmentId == departmentId.Value);

                return q.OrderByDescending(l => l.StartDate);
            })).ToList();

            var employees = (await _employeeRepository.GetAllAsync())
                .ToDictionary(e => e.Id, e => $"{e.FirstName} {e.LastName}".Trim());

            return leaves.Select(l =>
            {
                employees.TryGetValue(l.EmployeeId, out var empName);
                return l.ToDto(empName);
            }).ToList();
        }

        public async Task<PagedResult<LeaveRequestDto>> GetPagedAsync(
            int page,
            int pageSize,
            Guid? employeeId = null,
            string? status = null,
            string? search = null,
            Guid? departmentId = null)
        {
            var statusFilter = string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToLowerInvariant();
            var searchFilter = string.IsNullOrWhiteSpace(search) ? null : search.Trim().ToLowerInvariant();

            var (items, totalCount) = await _repository.GetPagedAsync(
                page,
                pageSize,
                q =>
                {
                    if (employeeId.HasValue)
                        q = q.Where(l => l.EmployeeId == employeeId.Value);

                    if (departmentId.HasValue)
                        q = q.Where(l => l.Employee.DepartmentId == departmentId.Value);

                    if (statusFilter != null)
                        q = q.Where(l => l.Status.ToLower() == statusFilter);

                    if (searchFilter != null)
                    {
                        q = q.Where(l =>
                            l.LeaveType.ToLower().Contains(searchFilter) ||
                            l.Reason.ToLower().Contains(searchFilter) ||
                            (l.Employee.FirstName + " " + l.Employee.LastName).ToLower().Contains(searchFilter));
                    }

                    return q;
                },
                q => q.OrderByDescending(l => l.StartDate).ThenByDescending(l => l.CreatedDate));

            var empIds = items.Select(l => l.EmployeeId).Distinct().ToList();
            var employees = empIds.Count > 0
                ? (await _employeeRepository.FindAsync(e => empIds.Contains(e.Id)))
                    .ToDictionary(e => e.Id, e => $"{e.FirstName} {e.LastName}".Trim())
                : new Dictionary<Guid, string>();

            return new PagedResult<LeaveRequestDto>
            {
                Items = items.Select(l =>
                {
                    employees.TryGetValue(l.EmployeeId, out var empName);
                    return l.ToDto(empName);
                }).ToList(),
                TotalCount = totalCount,
                Page = Math.Max(1, page),
                PageSize = Math.Clamp(pageSize, 1, 100)
            };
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

        public async Task<IEnumerable<LeaveBalanceDto>> GetBalancesAsync(Guid employeeId, int? year = null)
        {
            var employee = await _employeeRepository.GetByIdAsync(employeeId);
            if (employee == null)
                throw new NotFoundException($"Employee '{employeeId}' not found.");

            var targetYear = year ?? DateTime.UtcNow.Year;
            var leavesInYear = (await _repository.FindAsync(l => l.EmployeeId == employeeId))
                .Where(l => l.StartDate.Year == targetYear)
                .ToList();

            var balances = new List<LeaveBalanceDto>();
            foreach (var entry in AnnualAllowances)
            {
                var used = leavesInYear
                    .Where(l => l.Status == "Approved" && l.LeaveType.Equals(entry.Key, StringComparison.OrdinalIgnoreCase))
                    .Sum(l => l.TotalDays);

                var pending = leavesInYear
                    .Where(l => l.Status == "Pending" && l.LeaveType.Equals(entry.Key, StringComparison.OrdinalIgnoreCase))
                    .Sum(l => l.TotalDays);

                decimal? remaining = entry.Value.HasValue
                    ? Math.Max(0m, entry.Value.Value - used - pending)
                    : null;

                balances.Add(new LeaveBalanceDto
                {
                    LeaveType = entry.Key,
                    Year = targetYear,
                    AnnualAllowance = entry.Value,
                    UsedDays = used,
                    PendingDays = pending,
                    RemainingDays = remaining
                });
            }

            return balances;
        }

        public async Task<int> GetPendingCountAsync(Guid? departmentId = null)
        {
            var pending = await _repository.QueryAsync(q =>
            {
                q = q.Where(l => l.Status == "Pending");
                if (departmentId.HasValue)
                    q = q.Where(l => l.Employee.DepartmentId == departmentId.Value);

                return q;
            });

            return pending.Count();
        }

        public async Task<IEnumerable<TeamLeaveCalendarItemDto>> GetApprovedCalendarAsync(
            int year,
            int month,
            Guid? departmentId = null)
        {
            var safeYear = Math.Clamp(year, 2000, 2100);
            var safeMonth = Math.Clamp(month, 1, 12);
            var monthStart = new DateTime(safeYear, safeMonth, 1);
            var nextMonthStart = monthStart.AddMonths(1);

            var leaves = (await _repository.QueryAsync(q =>
            {
                q = q.Where(l =>
                    l.Status == "Approved" &&
                    l.StartDate < nextMonthStart &&
                    l.EndDate >= monthStart);

                if (departmentId.HasValue)
                    q = q.Where(l => l.Employee.DepartmentId == departmentId.Value);

                return q.OrderBy(l => l.StartDate);
            })).ToList();

            var empIds = leaves.Select(l => l.EmployeeId).Distinct().ToList();
            var employees = empIds.Count > 0
                ? (await _employeeRepository.FindAsync(e => empIds.Contains(e.Id))).ToDictionary(e => e.Id)
                : new Dictionary<Guid, Employee>();

            var deptIds = employees.Values.Select(e => e.DepartmentId).Distinct().ToList();
            var departments = deptIds.Count > 0 && _departmentRepository != null
                ? (await _departmentRepository.FindAsync(d => deptIds.Contains(d.Id))).ToDictionary(d => d.Id, d => d.Name)
                : new Dictionary<Guid, string>();

            return leaves.Select(l =>
            {
                employees.TryGetValue(l.EmployeeId, out var emp);
                string deptName = string.Empty;
                if (emp != null)
                {
                    departments.TryGetValue(emp.DepartmentId, out deptName!);
                }

                return new TeamLeaveCalendarItemDto
                {
                    Id = l.Id,
                    EmployeeId = l.EmployeeId,
                    EmployeeName = emp != null ? $"{emp.FirstName} {emp.LastName}".Trim() : "Employee",
                    DepartmentId = emp?.DepartmentId,
                    DepartmentName = deptName ?? string.Empty,
                    LeaveType = l.LeaveType,
                    StartDate = l.StartDate,
                    EndDate = l.EndDate,
                    TotalDays = l.TotalDays
                };
            }).ToList();
        }

        public async Task<LeaveRequestDto> ApplyLeaveAsync(CreateLeaveRequestDto dto)
        {
            var employee = await _employeeRepository.GetByIdAsync(dto.EmployeeId);
            if (employee == null)
                throw new NotFoundException($"Employee '{dto.EmployeeId}' not found.");

            if (!employee.IsActive || !string.Equals(employee.Status, "Active", StringComparison.OrdinalIgnoreCase))
                throw new ForbiddenAccessException("Inactive employees cannot apply for leave.");

            var startDate = dto.StartDate.Date;
            var endDate = dto.EndDate.Date;
            if (endDate < startDate)
                throw new BusinessRuleException("End date cannot be earlier than start date.");

            var rawType = dto.LeaveType.Trim();
            var canonicalType = AnnualAllowances.Keys.FirstOrDefault(k => k.Equals(rawType, StringComparison.OrdinalIgnoreCase))
                ?? throw new BusinessRuleException($"Unsupported leave type '{dto.LeaveType}'.");

            var existingLeaves = (await _repository.FindAsync(l =>
                l.EmployeeId == dto.EmployeeId && l.Status != "Rejected")).ToList();

            var hasOverlap = existingLeaves.Any(l =>
                l.StartDate.Date <= endDate && l.EndDate.Date >= startDate);
            if (hasOverlap)
                throw new ConflictException("A pending or approved leave request already overlaps with these dates.");

            var holidays = _holidayRepository != null
                ? (await _holidayRepository.GetAllAsync()).ToList()
                : null;
            var calculatedDays = WorkingDaysHelper.CountWorkingDays(startDate, endDate, holidays);
            if (calculatedDays <= 0m)
                throw new BusinessRuleException("Leave request must include at least one working day (excluding weekends and company holidays).");

            if (AnnualAllowances[canonicalType] is decimal allowance)
            {
                var committedDays = existingLeaves
                    .Where(l => l.StartDate.Year == startDate.Year &&
                                l.LeaveType.Equals(canonicalType, StringComparison.OrdinalIgnoreCase))
                    .Sum(l => l.TotalDays);

                var remaining = Math.Max(0m, allowance - committedDays);
                if (committedDays + calculatedDays > allowance)
                {
                    throw new BusinessRuleException(
                        $"Insufficient {canonicalType} leave balance for {startDate.Year}. Requested {calculatedDays} day(s), remaining available: {remaining} day(s).");
                }
            }

            var leave = new LeaveRequest
            {
                Id = Guid.NewGuid(),
                EmployeeId = dto.EmployeeId,
                LeaveType = canonicalType,
                StartDate = startDate,
                EndDate = endDate,
                TotalDays = calculatedDays,
                Reason = dto.Reason.Trim(),
                Status = "Pending",
                CreatedDate = DateTime.UtcNow
            };

            await _repository.AddAsync(leave);
            await _repository.SaveChangesAsync();

            var fullName = $"{employee.FirstName} {employee.LastName}".Trim();
            if (_notificationService != null)
            {
                try
                {
                    await _notificationService.PublishAsync(
                        new NotificationEventDto
                        {
                            Type = "LeaveRequested",
                            Title = "New Leave Request",
                            Message = $"{fullName} requested {calculatedDays:0.##} working day(s) of {canonicalType} leave ({startDate:yyyy-MM-dd} to {endDate:yyyy-MM-dd}).",
                            RelatedUrl = "/leave"
                        },
                        targetDepartmentId: employee.DepartmentId,
                        notifyManagersAndAdmins: true,
                        organizationId: employee.OrganizationId);
                }
                catch
                {
                    // Non-fatal if notification dispatch encounters an issue
                }
            }

            return leave.ToDto(fullName);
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

            var employee = await _employeeRepository.GetByIdAsync(leave.EmployeeId);
            if (employee != null)
            {
                if (_emailSender != null && !string.IsNullOrWhiteSpace(employee.Email))
                {
                    try
                    {
                        await _emailSender.SendAsync(
                            employee.Email,
                            $"WorkforceHub Leave Request {status}",
                            $"Hello {employee.FirstName},\n\nYour {leave.LeaveType} leave request ({leave.StartDate:yyyy-MM-dd} to {leave.EndDate:yyyy-MM-dd}, {leave.TotalDays:0.##} day(s)) has been {status.ToLowerInvariant()}.\n\nReason: {leave.Reason}");
                    }
                    catch
                    {
                        // Do not fail persisted leave decision when outbound SMTP delivery is unavailable.
                    }
                }

                if (_notificationService != null && employee.ApplicationUserId.HasValue)
                {
                    try
                    {
                        await _notificationService.PublishAsync(
                            new NotificationEventDto
                            {
                                Type = "LeaveDecision",
                                Title = $"Leave Request {status}",
                                Message = $"Your {leave.LeaveType} leave ({leave.StartDate:yyyy-MM-dd} to {leave.EndDate:yyyy-MM-dd}) was {status.ToLowerInvariant()}.",
                                RelatedUrl = "/leave"
                            },
                            targetUserId: employee.ApplicationUserId.Value,
                            organizationId: employee.OrganizationId);
                    }
                    catch
                    {
                        // Non-fatal if notification dispatch encounters an issue
                    }
                }
            }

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
