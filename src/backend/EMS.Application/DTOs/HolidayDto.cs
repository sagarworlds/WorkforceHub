using System;

namespace EMS.Application.DTOs
{
    public class HolidayDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public bool IsRecurringAnnually { get; set; }
        public string? Description { get; set; }
    }

    public class CreateHolidayDto
    {
        public string Name { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public bool IsRecurringAnnually { get; set; }
        public string? Description { get; set; }
    }

    public class MonthlyTimesheetRowDto
    {
        public Guid EmployeeId { get; set; }
        public string EmployeeName { get; set; } = string.Empty;
        public string DepartmentName { get; set; } = string.Empty;
        public int Year { get; set; }
        public int Month { get; set; }
        public decimal WorkingDaysInMonth { get; set; }
        public int PresentDays { get; set; }
        public int LateDays { get; set; }
        public int HalfDays { get; set; }
        public int AbsentDays { get; set; }
        public decimal TotalHoursWorked { get; set; }
        public decimal ApprovedLeaveDays { get; set; }
    }
}
