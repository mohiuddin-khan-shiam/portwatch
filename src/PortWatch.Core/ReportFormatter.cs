using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PortWatch.Core;

/// <summary>
/// Builds and renders probe, readiness, and listener reports in terminal text, JSON, or Markdown.
/// </summary>
public sealed class ReportFormatter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    /// <summary>
    /// Aggregates individual probe results into a <see cref="BatchReport"/> with summary metrics.
    /// </summary>
    public static BatchReport BuildReport(IReadOnlyList<ProbeResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        var reachable = results.Count(r => r.IsReachable);
        var unreachable = results.Count - reachable;
        var latencies = results
            .Where(r => r.IsReachable && r.AvgLatencyMs.HasValue)
            .Select(r => r.AvgLatencyMs!.Value)
            .ToList();

        double? avgLatency = latencies.Count > 0 ? Math.Round(latencies.Average(), 2) : null;

        var summary = new BatchSummary(
            Total: results.Count,
            Reachable: reachable,
            Unreachable: unreachable,
            AvgLatencyMs: avgLatency,
            GeneratedAtUtc: DateTimeOffset.UtcNow);

        return new BatchReport(summary, results);
    }

    /// <summary>
    /// Formats a <see cref="BatchReport"/> using the selected output format.
    /// </summary>
    public static string FormatReport(BatchReport report, OutputFormat format)
    {
        ArgumentNullException.ThrowIfNull(report);

        return format switch
        {
            OutputFormat.Json => JsonSerializer.Serialize(report, JsonOptions),
            OutputFormat.Markdown => FormatReportMarkdown(report),
            OutputFormat.Text => FormatReportText(report),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unsupported output format.")
        };
    }

    /// <summary>
    /// Formats a <see cref="ReadinessResult"/> using the selected output format.
    /// </summary>
    public static string FormatReadiness(ReadinessResult result, OutputFormat format)
    {
        ArgumentNullException.ThrowIfNull(result);

        var endpoint = PortProber.FormatEndpoint(result.Host, result.Port);
        return format switch
        {
            OutputFormat.Json => JsonSerializer.Serialize(result, JsonOptions),
            OutputFormat.Markdown => FormatReadinessMarkdown(result, endpoint),
            OutputFormat.Text => FormatReadinessText(result, endpoint),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unsupported output format.")
        };
    }

    /// <summary>
    /// Formats local listeners or active TCP connections using the selected output format.
    /// </summary>
    public static string FormatListeners(IReadOnlyList<ListenerInfo> listeners, OutputFormat format)
    {
        ArgumentNullException.ThrowIfNull(listeners);

        return format switch
        {
            OutputFormat.Json => JsonSerializer.Serialize(listeners, JsonOptions),
            OutputFormat.Markdown => FormatListenersMarkdown(listeners),
            OutputFormat.Text => FormatListenersText(listeners),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unsupported output format.")
        };
    }

    private static string FormatReportText(BatchReport report)
    {
        var sb = new StringBuilder();
        var nameWidth = Math.Max(6, report.Results.Count == 0 ? 6 : report.Results.Max(r => r.Name.Length));
        var endpointWidth = Math.Max(8, report.Results.Count == 0 ? 8 : report.Results.Max(r => PortProber.FormatEndpoint(r.Host, r.Port).Length));

        sb.AppendLine($"{"TARGET".PadRight(nameWidth)}  {"ENDPOINT".PadRight(endpointWidth)}  {"STATUS",-9}  {"OK/TOT",-6}  {"AVG MS",8}  DETAIL");
        sb.AppendLine(new string('-', nameWidth + endpointWidth + 46));

        foreach (var result in report.Results)
        {
            var endpoint = PortProber.FormatEndpoint(result.Host, result.Port);
            var latency = result.AvgLatencyMs.HasValue
                ? result.AvgLatencyMs.Value.ToString("0.00", CultureInfo.InvariantCulture)
                : "-";
            var detail = result.IsReachable
                ? (result.ResolvedAddress ?? string.Empty)
                : (result.ErrorMessage ?? string.Empty);

            sb.AppendLine(
                $"{result.Name.PadRight(nameWidth)}  {endpoint.PadRight(endpointWidth)}  {result.Status,-9}  {($"{result.Succeeded}/{result.Attempts}"),-6}  {latency,8}  {detail}");
        }

        sb.AppendLine();
        var avgText = report.Summary.AvgLatencyMs.HasValue
            ? $"{report.Summary.AvgLatencyMs.Value.ToString("0.00", CultureInfo.InvariantCulture)} ms"
            : "n/a";
        sb.Append($"Summary: {report.Summary.Reachable}/{report.Summary.Total} reachable, {report.Summary.Unreachable} unreachable, avg latency: {avgText}");
        return sb.ToString();
    }

    private static string FormatReportMarkdown(BatchReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("| Target | Endpoint | Status | Success | Min (ms) | Avg (ms) | Max (ms) | Detail |");
        sb.AppendLine("| --- | --- | --- | --- | ---: | ---: | ---: | --- |");

        foreach (var result in report.Results)
        {
            var endpoint = PortProber.FormatEndpoint(result.Host, result.Port);
            var detail = result.IsReachable ? (result.ResolvedAddress ?? "") : (result.ErrorMessage ?? "");
            sb.AppendLine(
                $"| {EscapeMarkdown(result.Name)} | `{EscapeMarkdown(endpoint)}` | {result.Status} | {result.Succeeded}/{result.Attempts} | {FormatNum(result.MinLatencyMs)} | {FormatNum(result.AvgLatencyMs)} | {FormatNum(result.MaxLatencyMs)} | {EscapeMarkdown(detail)} |");
        }

        sb.AppendLine();
        var avgText = report.Summary.AvgLatencyMs.HasValue
            ? $"{FormatNum(report.Summary.AvgLatencyMs)} ms"
            : "n/a";
        sb.Append($"**Summary:** {report.Summary.Reachable}/{report.Summary.Total} reachable, {report.Summary.Unreachable} unreachable, average latency: {avgText}");
        return sb.ToString();
    }

    private static string FormatReadinessText(ReadinessResult result, string endpoint)
    {
        if (result.Ready)
        {
            var latency = result.FinalLatencyMs.HasValue
                ? $" (connect {result.FinalLatencyMs.Value.ToString("0.00", CultureInfo.InvariantCulture)} ms)"
                : string.Empty;
            return $"READY: {endpoint} accepted connections on attempt {result.Attempts} after {result.ElapsedMs.ToString("0.00", CultureInfo.InvariantCulture)} ms{latency}.";
        }

        var errorSuffix = string.IsNullOrWhiteSpace(result.LastError) ? string.Empty : $" Last error: {result.LastError}";
        return $"NOT READY: {endpoint} timed out after {result.Attempts} attempts ({result.ElapsedMs.ToString("0.00", CultureInfo.InvariantCulture)} ms, status={result.LastStatus}).{errorSuffix}";
    }

    private static string FormatReadinessMarkdown(ReadinessResult result, string endpoint)
    {
        var state = result.Ready ? "READY" : "NOT READY";
        var sb = new StringBuilder();
        sb.AppendLine("| Endpoint | State | Attempts | Elapsed (ms) | Final Latency (ms) | Last Status | Error |");
        sb.AppendLine("| --- | --- | ---: | ---: | ---: | --- | --- |");
        sb.Append(
            $"| `{EscapeMarkdown(endpoint)}` | {state} | {result.Attempts} | {FormatNum(result.ElapsedMs)} | {FormatNum(result.FinalLatencyMs)} | {result.LastStatus} | {EscapeMarkdown(result.LastError ?? "-")} |");
        return sb.ToString();
    }

    private static string FormatListenersText(IReadOnlyList<ListenerInfo> listeners)
    {
        if (listeners.Count == 0)
        {
            return "No matching listeners or connections found.";
        }

        var sb = new StringBuilder();
        sb.AppendLine($"{"PROTO",-5}  {"LOCAL",-26}  {"REMOTE",-26}  STATE");
        sb.AppendLine(new string('-', 72));

        foreach (var item in listeners)
        {
            var local = PortProber.FormatEndpoint(item.LocalAddress, item.LocalPort);
            var remote = item.RemoteAddress is not null && item.RemotePort.HasValue
                ? PortProber.FormatEndpoint(item.RemoteAddress, item.RemotePort.Value)
                : "-";
            sb.AppendLine($"{item.Protocol,-5}  {local,-26}  {remote,-26}  {item.State}");
        }

        sb.AppendLine();
        sb.Append($"Total: {listeners.Count}");
        return sb.ToString();
    }

    private static string FormatListenersMarkdown(IReadOnlyList<ListenerInfo> listeners)
    {
        if (listeners.Count == 0)
        {
            return "_No matching listeners or connections found._";
        }

        var sb = new StringBuilder();
        sb.AppendLine("| Proto | Local | Remote | State |");
        sb.AppendLine("| --- | --- | --- | --- |");

        foreach (var item in listeners)
        {
            var local = PortProber.FormatEndpoint(item.LocalAddress, item.LocalPort);
            var remote = item.RemoteAddress is not null && item.RemotePort.HasValue
                ? PortProber.FormatEndpoint(item.RemoteAddress, item.RemotePort.Value)
                : "-";
            sb.AppendLine($"| {EscapeMarkdown(item.Protocol)} | `{EscapeMarkdown(local)}` | `{EscapeMarkdown(remote)}` | {EscapeMarkdown(item.State)} |");
        }

        return sb.ToString().TrimEnd();
    }

    private static string FormatNum(double? value)
    {
        return value.HasValue ? value.Value.ToString("0.00", CultureInfo.InvariantCulture) : "-";
    }

    private static string EscapeMarkdown(string value)
    {
        return value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("|", "\\|", StringComparison.Ordinal)
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal);
    }
}
