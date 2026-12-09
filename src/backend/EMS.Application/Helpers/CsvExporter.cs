using System;
using System.Collections.Generic;
using System.Text;

namespace EMS.Application.Helpers
{
    public static class CsvExporter
    {
        public static byte[] BuildCsv<T>(
            IEnumerable<string> headers,
            IEnumerable<T> rows,
            Func<T, IEnumerable<string?>> rowSelector)
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", EscapeAll(headers)));

            foreach (var row in rows)
            {
                sb.AppendLine(string.Join(",", EscapeAll(rowSelector(row))));
            }

            return Encoding.UTF8.GetBytes(sb.ToString());
        }

        private static IEnumerable<string> EscapeAll(IEnumerable<string?> cells)
        {
            foreach (var cell in cells)
            {
                yield return EscapeCell(cell);
            }
        }

        public static string EscapeCell(string? value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            var sanitized = value;
            var trimmedStart = sanitized.TrimStart();
            if (sanitized[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ||
                (trimmedStart.Length > 0 && trimmedStart[0] is '=' or '+' or '-' or '@' or ';'))
            {
                sanitized = "'" + sanitized;
            }

            if (sanitized.Contains(',') || sanitized.Contains('"') || sanitized.Contains('\n') || sanitized.Contains('\r'))
            {
                return $"\"{sanitized.Replace("\"", "\"\"")}\"";
            }

            return sanitized;
        }
    }
}
