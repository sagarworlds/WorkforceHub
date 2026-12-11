using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Exceptions;
using EMS.Application.Interfaces;
using EMS.Application.Interfaces.Services;
using EMS.Domain.Entities;

namespace EMS.Application.Services
{
    public class HolidayService : IHolidayService
    {
        private readonly IGenericRepository<CompanyHoliday> _repository;

        public HolidayService(IGenericRepository<CompanyHoliday> repository)
        {
            _repository = repository;
        }

        public async Task<IEnumerable<HolidayDto>> GetAllAsync(int? year = null)
        {
            var holidays = (await _repository.GetAllAsync()).ToList();

            if (!year.HasValue)
            {
                return holidays
                    .OrderBy(h => h.Date)
                    .Select(ToDto)
                    .ToList();
            }

            var targetYear = year.Value;
            return holidays
                .Where(h => h.IsRecurringAnnually || h.Date.Year == targetYear)
                .Select(h =>
                {
                    var effectiveDate = h.IsRecurringAnnually
                        ? new DateTime(
                            targetYear,
                            h.Date.Month,
                            Math.Min(h.Date.Day, DateTime.DaysInMonth(targetYear, h.Date.Month)))
                        : h.Date.Date;

                    return new HolidayDto
                    {
                        Id = h.Id,
                        Name = h.Name,
                        Date = effectiveDate,
                        IsRecurringAnnually = h.IsRecurringAnnually,
                        Description = h.Description
                    };
                })
                .OrderBy(h => h.Date)
                .ToList();
        }

        public async Task<HolidayDto> CreateAsync(CreateHolidayDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Name))
                throw new BusinessRuleException("Holiday name is required.");

            var normalizedDate = dto.Date.Date;
            var existing = await _repository.FindAsync(h => h.Date == normalizedDate);
            if (existing.Any())
                throw new ConflictException($"A company holiday already exists for {normalizedDate:yyyy-MM-dd}.");

            var holiday = new CompanyHoliday
            {
                Id = Guid.NewGuid(),
                Name = dto.Name.Trim(),
                Date = normalizedDate,
                IsRecurringAnnually = dto.IsRecurringAnnually,
                Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim(),
                CreatedDate = DateTime.UtcNow
            };

            await _repository.AddAsync(holiday);
            await _repository.SaveChangesAsync();
            return ToDto(holiday);
        }

        public async Task<bool> DeleteAsync(Guid id)
        {
            var existing = await _repository.GetByIdAsync(id);
            if (existing == null)
                return false;

            _repository.Delete(existing);
            await _repository.SaveChangesAsync();
            return true;
        }

        private static HolidayDto ToDto(CompanyHoliday h) => new()
        {
            Id = h.Id,
            Name = h.Name,
            Date = h.Date,
            IsRecurringAnnually = h.IsRecurringAnnually,
            Description = h.Description
        };
    }
}
