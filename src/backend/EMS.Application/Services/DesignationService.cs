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
    public class DesignationService : IDesignationService
    {
        private readonly IGenericRepository<Designation> _repository;
        private readonly IGenericRepository<Employee> _employeeRepository;

        public DesignationService(
            IGenericRepository<Designation> repository,
            IGenericRepository<Employee> employeeRepository)
        {
            _repository = repository;
            _employeeRepository = employeeRepository;
        }

        public async Task<IEnumerable<DesignationDto>> GetAllAsync()
        {
            var designations = await _repository.GetAllAsync();
            return designations.Select(d => d.ToDto()).ToList();
        }

        public async Task<DesignationDto?> GetByIdAsync(Guid id)
        {
            var designation = await _repository.GetByIdAsync(id);
            return designation?.ToDto();
        }

        public async Task<DesignationDto> CreateAsync(CreateDesignationDto dto)
        {
            var normalizedName = dto.Name.Trim().ToLowerInvariant();
            var existing = await _repository.FindAsync(d => d.Name.ToLower() == normalizedName);
            if (existing.Any())
                throw new ConflictException($"A designation named '{dto.Name}' already exists.");

            var designation = dto.ToEntity();
            await _repository.AddAsync(designation);
            await _repository.SaveChangesAsync();
            return designation.ToDto();
        }

        public async Task<bool> UpdateAsync(Guid id, UpdateDesignationDto dto)
        {
            var designation = await _repository.GetByIdAsync(id);
            if (designation == null) return false;

            var normalizedName = dto.Name.Trim().ToLowerInvariant();
            var duplicate = await _repository.FindAsync(d => d.Id != id && d.Name.ToLower() == normalizedName);
            if (duplicate.Any())
                throw new ConflictException($"Another designation named '{dto.Name}' already exists.");

            designation.ApplyUpdate(dto);
            _repository.Update(designation);
            await _repository.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DeleteAsync(Guid id)
        {
            var designation = await _repository.GetByIdAsync(id);
            if (designation == null) return false;

            var assignedEmployees = await _employeeRepository.FindAsync(e => e.DesignationId == id);
            if (assignedEmployees.Any())
                throw new ConflictException("Cannot delete a designation while employees are assigned to it.");

            _repository.Delete(designation);
            await _repository.SaveChangesAsync();
            return true;
        }
    }
}
