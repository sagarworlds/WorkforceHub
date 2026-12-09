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
    public class DepartmentService : IDepartmentService
    {
        private readonly IGenericRepository<Department> _repository;
        private readonly IGenericRepository<Employee> _employeeRepository;

        public DepartmentService(
            IGenericRepository<Department> repository,
            IGenericRepository<Employee> employeeRepository)
        {
            _repository = repository;
            _employeeRepository = employeeRepository;
        }

        public async Task<IEnumerable<DepartmentDto>> GetAllAsync()
        {
            var departments = await _repository.GetAllAsync();
            return departments.Select(d => d.ToDto()).ToList();
        }

        public async Task<DepartmentDto?> GetByIdAsync(Guid id)
        {
            var department = await _repository.GetByIdAsync(id);
            return department?.ToDto();
        }

        public async Task<DepartmentDto> CreateAsync(CreateDepartmentDto dto)
        {
            var normalizedName = dto.Name.Trim().ToLowerInvariant();
            var existing = await _repository.FindAsync(d => d.Name.ToLower() == normalizedName);
            if (existing.Any())
                throw new ConflictException($"A department named '{dto.Name}' already exists.");

            var department = dto.ToEntity();
            await _repository.AddAsync(department);
            await _repository.SaveChangesAsync();
            return department.ToDto();
        }

        public async Task<bool> UpdateAsync(Guid id, UpdateDepartmentDto dto)
        {
            var department = await _repository.GetByIdAsync(id);
            if (department == null) return false;

            var normalizedName = dto.Name.Trim().ToLowerInvariant();
            var duplicate = await _repository.FindAsync(d => d.Id != id && d.Name.ToLower() == normalizedName);
            if (duplicate.Any())
                throw new ConflictException($"Another department named '{dto.Name}' already exists.");

            department.ApplyUpdate(dto);
            _repository.Update(department);
            await _repository.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DeleteAsync(Guid id)
        {
            var department = await _repository.GetByIdAsync(id);
            if (department == null) return false;

            var assignedEmployees = await _employeeRepository.FindAsync(e => e.DepartmentId == id);
            if (assignedEmployees.Any())
                throw new ConflictException("Cannot delete a department while employees are assigned to it.");

            _repository.Delete(department);
            await _repository.SaveChangesAsync();
            return true;
        }
    }
}
