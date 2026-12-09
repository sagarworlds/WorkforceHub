namespace EMS.Application.DTOs
{
    public class DashboardSummaryDto
    {
        public int? EmployeeCount { get; set; }
        public int DepartmentCount { get; set; }
        public int PendingLeavesCount { get; set; }
        public bool HasLinkedProfile { get; set; }
        public string? TodayAttendanceStatus { get; set; }
    }
}
