using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace PortWatch.Core;

/// <summary>
/// Performs asynchronous TCP port probes, batch connectivity checks, and endpoint parsing.
/// </summary>
public sealed class PortProber
{
    private static readonly JsonSerializerOptions InputJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>
    /// Probes a single TCP endpoint across one or more sequential attempts.
    /// </summary>
    public async Task<ProbeResult> ProbeAsync(
        string host,
        int port,
        int timeoutMs = 2000,
        int count = 1,
        string? name = null,
        CancellationToken cancellationToken = default)
    {
        ValidateHostAndPort(host, port);

        if (timeoutMs <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(timeoutMs), timeoutMs, "Timeout must be greater than zero.");
        }

        if (count <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "Attempt count must be at least 1.");
        }

        var trimmedHost = host.Trim();
        var targetName = string.IsNullOrWhiteSpace(name) ? FormatEndpoint(trimmedHost, port) : name.Trim();
        var samples = new List<ProbeSample>(count);
        string? resolvedAddress = null;
        string? lastError = null;
        var lastFailureStatus = ProbeStatus.Error;

        for (var attempt = 1; attempt <= count; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var (sample, remoteAddress) = await ProbeOnceAsync(
                trimmedHost,
                port,
                attempt,
                timeoutMs,
                cancellationToken).ConfigureAwait(false);

            samples.Add(sample);

            if (remoteAddress is not null)
            {
                resolvedAddress = remoteAddress;
            }

            if (sample.Status != ProbeStatus.Open)
            {
                lastFailureStatus = sample.Status;
                lastError = sample.ErrorMessage;
            }
        }

        var successfulLatencies = samples
            .Where(s => s.Status == ProbeStatus.Open && s.LatencyMs.HasValue)
            .Select(s => s.LatencyMs!.Value)
            .ToList();

        var succeeded = successfulLatencies.Count;
        var status = succeeded > 0 ? ProbeStatus.Open : lastFailureStatus;
        double? minLatency = succeeded > 0 ? Math.Round(successfulLatencies.Min(), 2) : null;
        double? avgLatency = succeeded > 0 ? Math.Round(successfulLatencies.Average(), 2) : null;
        double? maxLatency = succeeded > 0 ? Math.Round(successfulLatencies.Max(), 2) : null;
        var errorMessage = succeeded == count ? null : lastError;

        return new ProbeResult(
            Name: targetName,
            Host: trimmedHost,
            Port: port,
            Status: status,
            MinLatencyMs: minLatency,
            AvgLatencyMs: avgLatency,
            MaxLatencyMs: maxLatency,
            Attempts: count,
            Succeeded: succeeded,
            ResolvedAddress: resolvedAddress,
            ErrorMessage: errorMessage,
            Samples: samples);
    }

    /// <summary>
    /// Probes a collection of service targets concurrently while preserving input order.
    /// </summary>
    public async Task<IReadOnlyList<ProbeResult>> ProbeBatchAsync(
        IEnumerable<ServiceTarget> targets,
        int maxConcurrency = 8,
        int count = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(targets);

        if (maxConcurrency <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxConcurrency), maxConcurrency, "Concurrency must be at least 1.");
        }

        if (count <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "Attempt count must be at least 1.");
        }

        var targetList = targets.ToList();
        if (targetList.Count == 0)
        {
            return Array.Empty<ProbeResult>();
        }

        var results = new ProbeResult[targetList.Count];
        using var semaphore = new SemaphoreSlim(maxConcurrency, maxConcurrency);

        var tasks = targetList.Select(async (target, index) =>
        {
            await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                results[index] = await ProbeAsync(
                    target.Host,
                    target.Port,
                    target.TimeoutMs > 0 ? target.TimeoutMs : 2000,
                    count,
                    target.Name,
                    cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                semaphore.Release();
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);
        return results;
    }

    /// <summary>
    /// Parses an endpoint specification in <c>host:port</c> or <c>[ipv6]:port</c> form.
    /// </summary>
    public static (string Host, int Port) ParseEndpoint(string endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            throw new FormatException("Endpoint must not be empty.");
        }

        var trimmed = endpoint.Trim();
        string host;
        string portText;

        if (trimmed.StartsWith('['))
        {
            var closingBracket = trimmed.IndexOf(']');
            if (closingBracket <= 1 || closingBracket + 2 > trimmed.Length || trimmed[closingBracket + 1] != ':')
            {
                throw new FormatException($"Invalid bracketed IPv6 endpoint '{endpoint}'. Expected '[host]:port'.");
            }

            host = trimmed[1..closingBracket];
            portText = trimmed[(closingBracket + 2)..];
        }
        else
        {
            var separator = trimmed.LastIndexOf(':');
            if (separator <= 0 || separator == trimmed.Length - 1)
            {
                throw new FormatException($"Invalid endpoint '{endpoint}'. Expected 'host:port'.");
            }

            if (trimmed.IndexOf(':') != separator)
            {
                throw new FormatException($"Invalid IPv6 endpoint '{endpoint}'. Wrap IPv6 addresses in brackets like '[::1]:8080'.");
            }

            host = trimmed[..separator];
            portText = trimmed[(separator + 1)..];
        }

        if (!int.TryParse(portText, out var port) || port < 1 || port > 65535)
        {
            throw new FormatException($"Invalid port '{portText}' in endpoint '{endpoint}'. Must be between 1 and 65535.");
        }

        if (string.IsNullOrWhiteSpace(host))
        {
            throw new FormatException($"Missing host in endpoint '{endpoint}'.");
        }

        return (host.Trim(), port);
    }

    /// <summary>
    /// Loads batch probe targets from either a JSON array or an object containing a <c>services</c> array.
    /// </summary>
    public static IReadOnlyList<ServiceTarget> LoadTargetsFromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new FormatException("Service configuration JSON must not be empty.");
        }

        using var document = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });

        List<ServiceTarget>? rawTargets;
        if (document.RootElement.ValueKind == JsonValueKind.Array)
        {
            rawTargets = JsonSerializer.Deserialize<List<ServiceTarget>>(document.RootElement.GetRawText(), InputJsonOptions);
        }
        else if (document.RootElement.ValueKind == JsonValueKind.Object)
        {
            JsonElement servicesElement = default;
            var found = false;

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Name.Equals("services", StringComparison.OrdinalIgnoreCase))
                {
                    servicesElement = property.Value;
                    found = true;
                    break;
                }
            }

            if (!found || servicesElement.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException("JSON object must contain a 'services' array.");
            }

            rawTargets = JsonSerializer.Deserialize<List<ServiceTarget>>(servicesElement.GetRawText(), InputJsonOptions);
        }
        else
        {
            throw new FormatException("Service configuration JSON must be an array or an object with a 'services' array.");
        }

        if (rawTargets is null)
        {
            return Array.Empty<ServiceTarget>();
        }

        var validated = new List<ServiceTarget>(rawTargets.Count);
        foreach (var target in rawTargets)
        {
            ValidateHostAndPort(target.Host, target.Port);
            var timeoutMs = target.TimeoutMs > 0 ? target.TimeoutMs : 2000;
            var name = string.IsNullOrWhiteSpace(target.Name) ? FormatEndpoint(target.Host.Trim(), target.Port) : target.Name.Trim();
            validated.Add(target with { Name = name, Host = target.Host.Trim(), TimeoutMs = timeoutMs });
        }

        return validated;
    }

    internal static void ValidateHostAndPort(string host, int port)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new ArgumentException("Host must not be empty.", nameof(host));
        }

        if (port < 1 || port > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port), port, "Port must be between 1 and 65535.");
        }
    }

    internal static string FormatEndpoint(string host, int port)
    {
        return host.Contains(':', StringComparison.Ordinal) && !host.StartsWith('[')
            ? $"[{host}]:{port}"
            : $"{host}:{port}";
    }

    private static async Task<(ProbeSample Sample, string? RemoteAddress)> ProbeOnceAsync(
        string host,
        int port,
        int attempt,
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        var timestamp = DateTimeOffset.UtcNow;
        var stopwatch = Stopwatch.StartNew();

        using var client = new TcpClient();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeoutMs);

        try
        {
            await client.ConnectAsync(host, port, timeoutCts.Token).ConfigureAwait(false);
            stopwatch.Stop();

            var rawAddress = (client.Client.RemoteEndPoint as IPEndPoint)?.Address;
            var remoteAddress = rawAddress is not null
                ? (rawAddress.IsIPv4MappedToIPv6 ? rawAddress.MapToIPv4() : rawAddress).ToString()
                : null;
            var latencyMs = Math.Round(stopwatch.Elapsed.TotalMilliseconds, 2);
            return (new ProbeSample(attempt, ProbeStatus.Open, latencyMs, null, timestamp), remoteAddress);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            stopwatch.Stop();
            return (new ProbeSample(attempt, ProbeStatus.TimedOut, null, $"Timed out after {timeoutMs} ms.", timestamp), null);
        }
        catch (SocketException ex)
        {
            stopwatch.Stop();
            var status = MapSocketError(ex.SocketErrorCode);
            return (new ProbeSample(attempt, status, null, $"{ex.SocketErrorCode}: {ex.Message}", timestamp), null);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return (new ProbeSample(attempt, ProbeStatus.Error, null, ex.Message, timestamp), null);
        }
    }

    private static ProbeStatus MapSocketError(SocketError errorCode) => errorCode switch
    {
        SocketError.ConnectionRefused => ProbeStatus.Closed,
        SocketError.TimedOut => ProbeStatus.TimedOut,
        SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData => ProbeStatus.DnsError,
        _ => ProbeStatus.Error
    };
}
