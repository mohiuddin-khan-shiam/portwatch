using System.Diagnostics;

namespace PortWatch.Core;

/// <summary>
/// Polls a TCP endpoint with exponential backoff until it accepts connections or times out.
/// </summary>
public sealed class ReadinessPoller
{
    private readonly PortProber _prober;

    public ReadinessPoller(PortProber? prober = null)
    {
        _prober = prober ?? new PortProber();
    }

    /// <summary>
    /// Waits for <paramref name="host"/>:<paramref name="port"/> to accept TCP connections.
    /// </summary>
    public async Task<ReadinessResult> WaitForReadyAsync(
        string host,
        int port,
        ReadinessOptions? options = null,
        Action<int, ProbeResult, TimeSpan>? onAttempt = null,
        CancellationToken cancellationToken = default)
    {
        PortProber.ValidateHostAndPort(host, port);

        var opts = options ?? new ReadinessOptions();
        ValidateOptions(opts);

        var trimmedHost = host.Trim();
        var stopwatch = Stopwatch.StartNew();
        var deadline = TimeSpan.FromMilliseconds(opts.TimeoutMs);
        var currentDelayMs = (double)opts.InitialDelayMs;
        var attempt = 0;
        var lastStatus = ProbeStatus.Error;
        string? lastError = null;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            attempt++;

            var remainingBeforeProbe = deadline - stopwatch.Elapsed;
            var effectiveConnectTimeout = remainingBeforeProbe > TimeSpan.Zero
                ? Math.Max(1, (int)Math.Min(opts.ConnectTimeoutMs, Math.Ceiling(remainingBeforeProbe.TotalMilliseconds)))
                : 1;

            var result = await _prober.ProbeAsync(
                trimmedHost,
                port,
                timeoutMs: effectiveConnectTimeout,
                count: 1,
                cancellationToken: cancellationToken).ConfigureAwait(false);

            onAttempt?.Invoke(attempt, result, stopwatch.Elapsed);

            if (result.IsReachable)
            {
                stopwatch.Stop();
                return new ReadinessResult(
                    Host: trimmedHost,
                    Port: port,
                    Ready: true,
                    Attempts: attempt,
                    ElapsedMs: Math.Round(stopwatch.Elapsed.TotalMilliseconds, 2),
                    FinalLatencyMs: result.AvgLatencyMs,
                    LastStatus: result.Status,
                    LastError: null);
            }

            lastStatus = result.Status;
            lastError = result.ErrorMessage;

            var remaining = deadline - stopwatch.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                stopwatch.Stop();
                return new ReadinessResult(
                    Host: trimmedHost,
                    Port: port,
                    Ready: false,
                    Attempts: attempt,
                    ElapsedMs: Math.Round(stopwatch.Elapsed.TotalMilliseconds, 2),
                    FinalLatencyMs: null,
                    LastStatus: lastStatus,
                    LastError: lastError ?? $"Endpoint did not become ready within {opts.TimeoutMs} ms.");
            }

            var waitMs = Math.Min(currentDelayMs, remaining.TotalMilliseconds);
            var waitDuration = TimeSpan.FromMilliseconds(Math.Max(1, waitMs));
            await Task.Delay(waitDuration, cancellationToken).ConfigureAwait(false);

            currentDelayMs = Math.Min(opts.MaxDelayMs, currentDelayMs * opts.BackoffFactor);
        }
    }

    private static void ValidateOptions(ReadinessOptions options)
    {
        if (options.TimeoutMs <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.TimeoutMs, "TimeoutMs must be greater than zero.");
        }

        if (options.InitialDelayMs <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.InitialDelayMs, "InitialDelayMs must be greater than zero.");
        }

        if (options.MaxDelayMs < options.InitialDelayMs)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxDelayMs, "MaxDelayMs must be greater than or equal to InitialDelayMs.");
        }

        if (options.BackoffFactor < 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.BackoffFactor, "BackoffFactor must be at least 1.0.");
        }

        if (options.ConnectTimeoutMs <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.ConnectTimeoutMs, "ConnectTimeoutMs must be greater than zero.");
        }
    }
}
