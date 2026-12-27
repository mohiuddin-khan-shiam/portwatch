namespace PortWatch.Core;

/// <summary>
/// Outcome of an individual or aggregated TCP port probe.
/// </summary>
public enum ProbeStatus
{
    Open,
    Closed,
    TimedOut,
    DnsError,
    Error
}

/// <summary>
/// Supported output formats for CLI and library reports.
/// </summary>
public enum OutputFormat
{
    Text,
    Json,
    Markdown
}

/// <summary>
/// Defines a TCP endpoint target for batch connectivity checks.
/// </summary>
public sealed record ServiceTarget(
    string Name,
    string Host,
    int Port,
    int TimeoutMs = 2000,
    string? Description = null);

/// <summary>
/// Single TCP connection probe sample.
/// </summary>
public sealed record ProbeSample(
    int Attempt,
    ProbeStatus Status,
    double? LatencyMs,
    string? ErrorMessage,
    DateTimeOffset TimestampUtc);

/// <summary>
/// Aggregated result for probing a single endpoint across one or more attempts.
/// </summary>
public sealed record ProbeResult(
    string Name,
    string Host,
    int Port,
    ProbeStatus Status,
    double? MinLatencyMs,
    double? AvgLatencyMs,
    double? MaxLatencyMs,
    int Attempts,
    int Succeeded,
    string? ResolvedAddress,
    string? ErrorMessage,
    IReadOnlyList<ProbeSample> Samples)
{
    /// <summary>
    /// Gets a value indicating whether at least one probe attempt connected successfully.
    /// </summary>
    public bool IsReachable => Succeeded > 0 && Status == ProbeStatus.Open;
}

/// <summary>
/// Backoff and timeout settings for <see cref="ReadinessPoller"/>.
/// </summary>
public sealed record ReadinessOptions(
    int TimeoutMs = 30000,
    int InitialDelayMs = 200,
    int MaxDelayMs = 2000,
    double BackoffFactor = 1.5,
    int ConnectTimeoutMs = 1500);

/// <summary>
/// Outcome of waiting for a TCP endpoint to become reachable.
/// </summary>
public sealed record ReadinessResult(
    string Host,
    int Port,
    bool Ready,
    int Attempts,
    double ElapsedMs,
    double? FinalLatencyMs,
    ProbeStatus LastStatus,
    string? LastError);

/// <summary>
/// Describes a local listening socket or active TCP connection.
/// </summary>
public sealed record ListenerInfo(
    string Protocol,
    string LocalAddress,
    int LocalPort,
    string? RemoteAddress,
    int? RemotePort,
    string State);

/// <summary>
/// High-level counts and latency summary for a batch probe run.
/// </summary>
public sealed record BatchSummary(
    int Total,
    int Reachable,
    int Unreachable,
    double? AvgLatencyMs,
    DateTimeOffset GeneratedAtUtc);

/// <summary>
/// Complete batch connectivity report suitable for text, JSON, or Markdown rendering.
/// </summary>
public sealed record BatchReport(
    BatchSummary Summary,
    IReadOnlyList<ProbeResult> Results);
