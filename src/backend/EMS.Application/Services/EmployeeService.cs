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
    public class EmployeeService : IEmployeeService
    {
        private readonly IGenericRepository<Employee> _employeeRepository;
        private readonly IGenericRepository<Department> _departmentRepository;
        private readonly IGenericRepository<Designation> _designationRepository;
        private readonly IGenericRepository<ApplicationUser> _userRepository;

        public EmployeeService(
            IGenericRepository<Employee> employeeRepository,
            IGenericRepository<Department> departmentRepository,
            IGenericRepository<Designation> designationRepository,
            IGenericRepository<ApplicationUser> userRepository)
        {
            _employeeRepository = employeeRepository;
            _departmentRepository = departmentRepository;
            _designationRepository = designationRepository;
            _userRepository = userRepository;
        }

        public async Task<IEnumerable<EmployeeDto>> GetAllAsync()
        {
            var employees = (await _employeeRepository.GetAllAsync()).ToList();
            var departments = (await _departmentRepository.GetAllAsync()).ToDictionary(d => d.Id, d => d.Name);
            var designations = (await _designationRepository.GetAllAsync()).ToDictionary(d => d.Id, d => d.Name);
            var users = (await _userRepository.GetAllAsync()).ToDictionary(u => u.Id, u => u.UserName);

            return employees.Select(emp =>
            {
                departments.TryGetValue(emp.DepartmentId, out var deptName);
                designations.TryGetValue(emp.DesignationId, out var desigName);
                string? linkedUser = null;
                if (emp.ApplicationUserId.HasValue)
                {
                    users.TryGetValue(emp.ApplicationUserId.Value, out linkedUser);
                }

                return emp.ToDto(deptName, desigName, linkedUser);
            }).ToList();
        }

        public async Task<PagedResult<EmployeeDto>> GetPagedAsync(
            int page,
            int pageSize,
            string? search = null,
            string? linked = null)
        {
            var queryText = string.IsNullOrWhiteSpace(search) ? null : search.Trim().ToLowerInvariant();
            var linkFilter = string.IsNullOrWhiteSpace(linked) ? null : linked.Trim().ToLowerInvariant();

            var (items, totalCount) = await _employeeRepository.GetPagedAsync(
                page,
                pageSize,
                q =>
                {
                    if (linkFilter == "linked")
                        q = q.Where(e => e.ApplicationUserId != null);
                    else if (linkFilter == "unlinked")
                        q = q.Where(e => e.ApplicationUserId == null);

                    if (queryText != null)
                    {
                        q = q.Where(e =>
                            e.FirstName.ToLower().Contains(queryText) ||
                            e.LastName.ToLower().Contains(queryText) ||
                            (e.FirstName + " " + e.LastName).ToLower().Contains(queryText) ||
                            e.Email.ToLower().Contains(queryText) ||
                            e.Department.Name.ToLower().Contains(queryText) ||
                            e.Designation.Name.ToLower().Contains(queryText));
                    }

                    return q;
                },
                q => q.OrderBy(e => e.LastName).ThenBy(e => e.FirstName));

            var deptIds = items.Select(e => e.DepartmentId).Distinct().ToList();
            var desigIds = items.Select(e => e.DesignationId).Distinct().ToList();
            var userIds = items.Where(e => e.ApplicationUserId.HasValue).Select(e => e.ApplicationUserId!.Value).Distinct().ToList();

            var departments = deptIds.Count > 0
                ? (await _departmentRepository.FindAsync(d => deptIds.Contains(d.Id))).ToDictionary(d => d.Id, d => d.Name)
                : new Dictionary<Guid, string>();
            var designations = desigIds.Count > 0
                ? (await _designationRepository.FindAsync(d => desigIds.Contains(d.Id))).ToDictionary(d => d.Id, d => d.Name)
                : new Dictionary<Guid, string>();
            var users = userIds.Count > 0
                ? (await _userRepository.FindAsync(u => userIds.Contains(u.Id))).ToDictionary(u => u.Id, u => u.UserName)
                : new Dictionary<Guid, string>();

            return new PagedResult<EmployeeDto>
            {
                Items = items.Select(emp =>
                {
                    departments.TryGetValue(emp.DepartmentId, out var deptName);
                    designations.TryGetValue(emp.DesignationId, out var desigName);
                    string? linkedUser = null;
                    if (emp.ApplicationUserId.HasValue)
                    {
                        users.TryGetValue(emp.ApplicationUserId.Value, out linkedUser);
                    }
                    return emp.ToDto(deptName, desigName, linkedUser);
                }).ToList(),
                TotalCount = totalCount,
                Page = Math.Max(1, page),
                PageSize = Math.Clamp(pageSize, 1, 100)
            };
        }

        public async Task<EmployeeDto?> GetByIdAsync(Guid id)
        {
            var employee = await _employeeRepository.GetByIdAsync(id);
            if (employee == null) return null;

            return await MapWithLookupsAsync(employee);
        }

        public async Task<EmployeeDto?> GetByUserIdAsync(Guid userId)
        {
            var employees = await _employeeRepository.FindAsync(e => e.ApplicationUserId == userId);
            var employee = employees.FirstOrDefault();
            if (employee == null) return null;

            return await MapWithLookupsAsync(employee);
        }

        public async Task<EmployeeDto> CreateAsync(CreateEmployeeDto dto)
        {
            await EnsureValidReferencesAsync(dto.DepartmentId, dto.DesignationId);

            var normalizedEmail = dto.Email.Trim().ToLowerInvariant();
            var existingEmail = await _employeeRepository.FindAsync(e => e.Email.ToLower() == normalizedEmail);
            if (existingEmail.Any())
                throw new ConflictException($"An employee with email '{dto.Email}' already exists.");

            var employee = dto.ToEntity();

            if (employee.ApplicationUserId == null)
            {
                employee.ApplicationUserId = await FindAvailableUserIdByEmailAsync(normalizedEmail);
            }
            else
            {
                var linkedUser = await _userRepository.GetByIdAsync(employee.ApplicationUserId.Value);
                if (linkedUser == null)
                    throw new BusinessRuleException("Specified ApplicationUserId does not exist.");

                var alreadyLinked = await _employeeRepository.FindAsync(e => e.ApplicationUserId == employee.ApplicationUserId);
                if (alreadyLinked.Any())
                    throw new ConflictException("The specified user account is already linked to another employee.");
            }

            await _employeeRepository.AddAsync(employee);
            await _employeeRepository.SaveChangesAsync();

            return await MapWithLookupsAsync(employee);
        }

        public async Task<EmployeeInviteDto> GenerateInviteAsync(Guid employeeId)
        {
            var employee = await _employeeRepository.GetByIdAsync(employeeId);
            if (employee == null)
                throw new NotFoundException($"Employee '{employeeId}' not found.");

            if (employee.ApplicationUserId.HasValue)
                throw new ConflictException("This employee already has a linked user account.");

            if (!employee.IsActive)
                throw new BusinessRuleException("Cannot generate an invite for an inactive employee.");

            var code = InviteCodeHelper.GenerateCode();
            var expiresAt = DateTime.UtcNow.AddDays(7);

            employee.InviteTokenHash = InviteCodeHelper.HashCode(code);
            employee.InviteTokenExpiresAt = expiresAt;
            employee.UpdatedDate = DateTime.UtcNow;

            _employeeRepository.Update(employee);
            await _employeeRepository.SaveChangesAsync();

            return new EmployeeInviteDto
            {
                EmployeeId = employee.Id,
                EmployeeName = $"{employee.FirstName} {employee.LastName}".Trim(),
                Email = employee.Email,
                InviteCode = code,
                ExpiresAt = expiresAt
            };
        }

        public async Task<bool> UpdateAsync(Guid id, UpdateEmployeeDto dto)
        {
            var employee = await _employeeRepository.GetByIdAsync(id);
            if (employee == null) return false;

            await EnsureValidReferencesAsync(dto.DepartmentId, dto.DesignationId);

            var normalizedEmail = dto.Email.Trim().ToLowerInvariant();
            var duplicateEmail = await _employeeRepository.FindAsync(e => e.Id != id && e.Email.ToLower() == normalizedEmail);
            if (duplicateEmail.Any())
                throw new ConflictException($"Another employee with email '{dto.Email}' already exists.");

            employee.ApplyUpdate(dto);

            if (employee.ApplicationUserId == null)
            {
                employee.ApplicationUserId = await FindAvailableUserIdByEmailAsync(normalizedEmail, id);
            }

            if (employee.ApplicationUserId.HasValue)
            {
                employee.InviteTokenHash = null;
                employee.InviteTokenExpiresAt = null;
            }

            _employeeRepository.Update(employee);
            await _employeeRepository.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DeleteAsync(Guid id)
        {
            var employee = await _employeeRepository.GetByIdAsync(id);
            if (employee == null) return false;

            _employeeRepository.Delete(employee);
            await _employeeRepository.SaveChangesAsync();
            return true;
        }

        private async Task EnsureValidReferencesAsync(Guid departmentId, Guid designationId)
        {
            var dept = await _departmentRepository.GetByIdAsync(departmentId);
            if (dept == null)
                throw new BusinessRuleException($"Department '{departmentId}' does not exist.");

            var desig = await _designationRepository.GetByIdAsync(designationId);
            if (desig == null)
                throw new BusinessRuleException($"Designation '{designationId}' does not exist.");
        }

        private async Task<Guid?> FindAvailableUserIdByEmailAsync(string normalizedEmail, Guid? excludeEmployeeId = null)
        {
            // Only verified (admin-created or invite-verified) accounts may auto-link by email
            var matchingUsers = await _userRepository.FindAsync(u =>
                u.IsEmailVerified && u.Email.ToLower() == normalizedEmail);
            var user = matchingUsers.FirstOrDefault();
            if (user == null) return null;

            var existingLink = await _employeeRepository.FindAsync(e =>
                e.ApplicationUserId == user.Id && (!excludeEmployeeId.HasValue || e.Id != excludeEmployeeId.Value));

            return existingLink.Any() ? null : user.Id;
        }

        private async Task<EmployeeDto> MapWithLookupsAsync(Employee employee)
        {
            var dept = await _departmentRepository.GetByIdAsync(employee.DepartmentId);
            var desig = await _designationRepository.GetByIdAsync(employee.DesignationId);
            string? linkedUserName = null;
            if (employee.ApplicationUserId.HasValue)
            {
                linkedUserName = (await _userRepository.GetByIdAsync(employee.ApplicationUserId.Value))?.UserName;
            }

            return employee.ToDto(dept?.Name, desig?.Name, linkedUserName);
        }
    }
}
