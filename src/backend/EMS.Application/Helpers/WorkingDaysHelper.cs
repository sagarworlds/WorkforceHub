using System;
using System.Collections.Generic;
using System.Linq;
using EMS.Domain.Entities;

namespace EMS.Application.Helpers
{
    public static class WorkingDaysHelper
    {
        public static bool IsHolidayDate(DateTime date, IReadOnlyCollection<CompanyHoliday>? holidays)
        {
            if (holidays == null || holidays.Count == 0)
                return false;

            var target = date.Date;
            return holidays.Any(h =>
                h.Date.Date == target ||
                (h.IsRecurringAnnually && h.Date.Month == target.Month && h.Date.Day == target.Day));
        }

        public static decimal CountWorkingDays(
            DateTime startDate,
            DateTime endDate,
            IReadOnlyCollection<CompanyHoliday>? holidays = null)
        {
            var start = startDate.Date;
            var end = endDate.Date;
            if (end < start)
                return 0m;

            var workingDays = 0m;
            for (var cursor = start; cursor <= end; cursor = cursor.AddDays(1))
            {
                if (cursor.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                    continue;

                if (IsHolidayDate(cursor, holidays))
                    continue;

                workingDays += 1m;
            }

            return workingDays;
        }
    }
}
