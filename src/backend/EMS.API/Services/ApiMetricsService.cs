using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace EMS.API.Services
{
    public class ApiMetricsService
    {
        private readonly DateTimeOffset _startedAt = DateTimeOffset.UtcNow;
        private readonly ConcurrentDictionary<string, long> _requestCounts = new();
        private double _totalDurationSeconds;
        private long _totalDurationSamples;
        private readonly object _durationLock = new();

        public void RecordRequest(string method, string path, int statusCode, double elapsedSeconds)
        {
            var normalizedPath = NormalizePath(path);
            var key = $"{method.ToUpperInvariant()}|{normalizedPath}|{statusCode}";
            _requestCounts.AddOrUpdate(key, 1, (_, prev) => prev + 1);

            lock (_durationLock)
            {
                _totalDurationSeconds += elapsedSeconds;
                _totalDurationSamples++;
            }
        }

        public string RenderPrometheusText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# HELP ems_http_requests_total Total HTTP requests processed by WorkforceHub API.");
            sb.AppendLine("# TYPE ems_http_requests_total counter");
            foreach (var kv in _requestCounts)
            {
                var parts = kv.Key.Split('|');
                if (parts.Length == 3)
                {
                    sb.AppendLine($"ems_http_requests_total{{method=\"{parts[0]}\",route=\"{parts[1]}\",status=\"{parts[2]}\"}} {kv.Value}");
                }
            }

            double sum;
            long count;
            lock (_durationLock)
            {
                sum = _totalDurationSeconds;
                count = _totalDurationSamples;
            }

            sb.AppendLine("# HELP ems_http_request_duration_seconds Accumulated HTTP request duration.");
            sb.AppendLine("# TYPE ems_http_request_duration_seconds summary");
            sb.AppendLine($"ems_http_request_duration_seconds_sum {sum.ToString("F6", CultureInfo.InvariantCulture)}");
            sb.AppendLine($"ems_http_request_duration_seconds_count {count}");

            var uptime = (DateTimeOffset.UtcNow - _startedAt).TotalSeconds;
            var workingSet = Process.GetCurrentProcess().WorkingSet64;

            sb.AppendLine("# HELP ems_process_uptime_seconds Process uptime in seconds.");
            sb.AppendLine("# TYPE ems_process_uptime_seconds gauge");
            sb.AppendLine($"ems_process_uptime_seconds {uptime.ToString("F2", CultureInfo.InvariantCulture)}");

            sb.AppendLine("# HELP ems_process_working_set_bytes Process resident working set bytes.");
            sb.AppendLine("# TYPE ems_process_working_set_bytes gauge");
            sb.AppendLine($"ems_process_working_set_bytes {workingSet}");

            return sb.ToString();
        }

        private static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return "/";

            var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < segments.Length; i++)
            {
                if (Guid.TryParse(segments[i], out _))
                {
                    segments[i] = "{id}";
                }
            }
            return "/" + string.Join('/', segments).ToLowerInvariant();
        }
    }
}
