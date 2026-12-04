using System.Collections.Concurrent;
using System.Diagnostics;

namespace EmployeeManagement.Api.Observability;

/// <summary>
/// Collects lightweight HTTP request metrics and renders them using the
/// Prometheus text exposition format.
/// </summary>
public sealed class RequestMetrics
{
    private readonly ConcurrentDictionary<string, long> _requestsByEndpoint = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> _errorsByEndpoint = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> _durationByEndpoint = new(StringComparer.Ordinal);

    private long _totalRequests;
    private long _totalErrors;
    private long _totalDurationTicks;

    /// <summary>
    /// Records a completed HTTP request.
    /// </summary>
    public void Record(string endpoint, int statusCode, long elapsedTicks)
    {
        Interlocked.Increment(ref _totalRequests);
        Interlocked.Add(ref _totalDurationTicks, elapsedTicks);

        _requestsByEndpoint.AddOrUpdate(endpoint, 1, (_, current) => current + 1);
        _durationByEndpoint.AddOrUpdate(endpoint, elapsedTicks, (_, current) => current + elapsedTicks);

        if (statusCode >= 500)
        {
            Interlocked.Increment(ref _totalErrors);
            _errorsByEndpoint.AddOrUpdate(endpoint, 1, (_, current) => current + 1);
        }
    }

    /// <summary>
    /// Renders the collected metrics in the Prometheus text exposition format.
    /// </summary>
    public string RenderPrometheus()
    {
        var lines = new List<string>
        {
            "# HELP http_requests_total Total number of HTTP requests handled.",
            "# TYPE http_requests_total counter",
            $"http_requests_total {_totalRequests}",
            "# HELP http_request_errors_total Total number of HTTP responses with a 5xx status.",
            "# TYPE http_request_errors_total counter",
            $"http_request_errors_total {_totalErrors}",
            "# HELP http_request_duration_milliseconds_total Total time spent handling HTTP requests.",
            "# TYPE http_request_duration_milliseconds_total counter",
            $"http_request_duration_milliseconds_total {ToMilliseconds(_totalDurationTicks):F3}",
            "# HELP http_endpoint_requests_total Number of HTTP requests handled, grouped by endpoint.",
            "# TYPE http_endpoint_requests_total counter"
        };

        foreach (var entry in _requestsByEndpoint.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            lines.Add($"http_endpoint_requests_total{{endpoint=\"{EscapeLabel(entry.Key)}\"}} {entry.Value}");
        }

        lines.Add("# HELP http_endpoint_errors_total Number of 5xx responses, grouped by endpoint.");
        lines.Add("# TYPE http_endpoint_errors_total counter");
        foreach (var entry in _errorsByEndpoint.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            lines.Add($"http_endpoint_errors_total{{endpoint=\"{EscapeLabel(entry.Key)}\"}} {entry.Value}");
        }

        lines.Add("# HELP http_endpoint_duration_milliseconds_total Time spent handling requests, grouped by endpoint.");
        lines.Add("# TYPE http_endpoint_duration_milliseconds_total counter");
        foreach (var entry in _durationByEndpoint.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            lines.Add($"http_endpoint_duration_milliseconds_total{{endpoint=\"{EscapeLabel(entry.Key)}\"}} {ToMilliseconds(entry.Value):F3}");
        }

        return string.Join('\n', lines) + "\n";
    }

    private static double ToMilliseconds(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    private static string EscapeLabel(string value) => value
        .Replace("\\", "\\\\")
        .Replace("\"", "\\\"")
        .Replace("\n", " ");
}
