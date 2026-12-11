using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EMS.Application.DTOs;

namespace EMS.Application.Interfaces.Services
{
    public interface IHolidayService
    {
        Task<IEnumerable<HolidayDto>> GetAllAsync(int? year = null);
        Task<HolidayDto> CreateAsync(CreateHolidayDto dto);
        Task<bool> DeleteAsync(Guid id);
    }
}
