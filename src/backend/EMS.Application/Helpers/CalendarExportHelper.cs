using System;
using System.Globalization;
using System.Text;
using EMS.Application.DTOs;

namespace EMS.Application.Helpers
{
    public static class CalendarExportHelper
    {
        public static byte[] BuildLeaveEventIcs(LeaveRequestDto leave)
        {
            var start = leave.StartDate.Date;
            var exclusiveEnd = leave.EndDate.Date.AddDays(1);
            var stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

            var employeeDisplay = string.IsNullOrWhiteSpace(leave.EmployeeName)
                ? "Employee"
                : leave.EmployeeName.Trim();

            var summary = EscapeText($"{employeeDisplay} - {leave.LeaveType} Leave");
            var description = EscapeText(
                $"Approved {leave.LeaveType} leave ({leave.TotalDays:0.##} day(s)). Reason: {leave.Reason}");

            var sb = new StringBuilder();
            sb.Append("BEGIN:VCALENDAR\r\n");
            sb.Append("VERSION:2.0\r\n");
            sb.Append("PRODID:-//WorkforceHub//EMS//EN\r\n");
            sb.Append("CALSCALE:GREGORIAN\r\n");
            sb.Append("METHOD:PUBLISH\r\n");
            sb.Append("BEGIN:VEVENT\r\n");
            sb.Append($"UID:leave-{leave.Id:N}@workforcehub\r\n");
            sb.Append($"DTSTAMP:{stamp}\r\n");
            sb.Append($"DTSTART;VALUE=DATE:{start.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}\r\n");
            sb.Append($"DTEND;VALUE=DATE:{exclusiveEnd.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}\r\n");
            sb.Append($"SUMMARY:{summary}\r\n");
            sb.Append($"DESCRIPTION:{description}\r\n");
            sb.Append("STATUS:CONFIRMED\r\n");
            sb.Append("TRANSP:OPAQUE\r\n");
            sb.Append("END:VEVENT\r\n");
            sb.Append("END:VCALENDAR\r\n");

            return Encoding.UTF8.GetBytes(sb.ToString());
        }

        public static string EscapeText(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            return value
                .Replace("\r\n", " ")
                .Replace('\r', ' ')
                .Replace('\n', ' ')
                .Replace("\\", "\\\\")
                .Replace(";", "\\;")
                .Replace(",", "\\,");
        }
    }
}
