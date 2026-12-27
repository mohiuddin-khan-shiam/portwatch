using System.Globalization;
using PortWatch.Core;

namespace PortWatch.Cli;

internal static class Program
{
    private const string Version = "0.1.0";

    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || IsHelpFlag(args[0]))
        {
            PrintUsage();
            return args.Length == 0 ? 2 : 0;
        }

        if (args[0] is "--version" or "-v")
        {
            Console.WriteLine($"portwatch {Version}");
            return 0;
        }

        using var cts = new CancellationTokenSource();
        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cts.Cancel();
        };

        Console.CancelKeyPress += cancelHandler;

        try
        {
            var command = args[0].ToLowerInvariant();
            var rest = args.Skip(1).ToArray();

            return command switch
            {
                "probe" => await RunProbeAsync(rest, cts.Token).ConfigureAwait(false),
                "check" => await RunCheckAsync(rest, cts.Token).ConfigureAwait(false),
                "wait" => await RunWaitAsync(rest, cts.Token).ConfigureAwait(false),
                "listen" => RunListen(rest),
                _ => UnknownCommand(args[0])
            };
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Cancelled.");
            return 130;
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or FileNotFoundException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 2;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }

    private static async Task<int> RunProbeAsync(string[] args, CancellationToken cancellationToken)
    {
        var timeoutMs = 2000;
        var count = 1;
        var format = OutputFormat.Text;
        var targets = new List<ServiceTarget>();

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (IsHelpFlag(arg))
            {
                PrintUsage();
                return 0;
            }

            switch (arg)
            {
                case "--timeout":
                    timeoutMs = ParsePositiveInt(RequireValue(args, ref i, arg), arg);
                    break;
                case "--count":
                    count = ParsePositiveInt(RequireValue(args, ref i, arg), arg);
                    break;
                case "--format":
                    format = ParseFormat(RequireValue(args, ref i, arg));
                    break;
                default:
                    if (arg.StartsWith('-'))
                    {
                        throw new ArgumentException($"Unknown option '{arg}' for probe command.");
                    }

                    var (host, port) = PortProber.ParseEndpoint(arg);
                    targets.Add(new ServiceTarget(arg, host, port, timeoutMs));
                    break;
            }
        }

        if (targets.Count == 0)
        {
            throw new ArgumentException("Provide at least one endpoint in host:port format.");
        }

        var normalized = targets.Select(t => t with { TimeoutMs = timeoutMs }).ToList();
        var prober = new PortProber();
        var results = await prober.ProbeBatchAsync(normalized, maxConcurrency: Math.Min(8, normalized.Count), count: count, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        var report = ReportFormatter.BuildReport(results);
        Console.WriteLine(ReportFormatter.FormatReport(report, format));
        return report.Summary.Unreachable == 0 ? 0 : 1;
    }

    private static async Task<int> RunCheckAsync(string[] args, CancellationToken cancellationToken)
    {
        string? filePath = null;
        var concurrency = 8;
        var count = 1;
        var format = OutputFormat.Text;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (IsHelpFlag(arg))
            {
                PrintUsage();
                return 0;
            }

            switch (arg)
            {
                case "--concurrency":
                    concurrency = ParsePositiveInt(RequireValue(args, ref i, arg), arg);
                    break;
                case "--count":
                    count = ParsePositiveInt(RequireValue(args, ref i, arg), arg);
                    break;
                case "--format":
                    format = ParseFormat(RequireValue(args, ref i, arg));
                    break;
                default:
                    if (arg.StartsWith('-'))
                    {
                        throw new ArgumentException($"Unknown option '{arg}' for check command.");
                    }

                    if (filePath is not null)
                    {
                        throw new ArgumentException("Only one services JSON file path may be specified.");
                    }

                    filePath = arg;
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("Provide the path to a services JSON file.");
        }

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException($"Services file not found: {filePath}", filePath);
        }

        var json = await File.ReadAllTextAsync(filePath, cancellationToken).ConfigureAwait(false);
        var targets = PortProber.LoadTargetsFromJson(json);

        var prober = new PortProber();
        var results = await prober.ProbeBatchAsync(targets, maxConcurrency: concurrency, count: count, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        var report = ReportFormatter.BuildReport(results);
        Console.WriteLine(ReportFormatter.FormatReport(report, format));
        return report.Summary.Unreachable == 0 ? 0 : 1;
    }

    private static async Task<int> RunWaitAsync(string[] args, CancellationToken cancellationToken)
    {
        string? endpoint = null;
        var timeoutMs = 30000;
        var initialDelayMs = 200;
        var maxDelayMs = 2000;
        var backoffFactor = 1.5;
        var connectTimeoutMs = 1500;
        var quiet = false;
        var format = OutputFormat.Text;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (IsHelpFlag(arg))
            {
                PrintUsage();
                return 0;
            }

            switch (arg)
            {
                case "--timeout":
                    timeoutMs = ParsePositiveInt(RequireValue(args, ref i, arg), arg);
                    break;
                case "--initial-delay":
                    initialDelayMs = ParsePositiveInt(RequireValue(args, ref i, arg), arg);
                    break;
                case "--max-delay":
                    maxDelayMs = ParsePositiveInt(RequireValue(args, ref i, arg), arg);
                    break;
                case "--backoff":
                    backoffFactor = ParseDoubleAtLeastOne(RequireValue(args, ref i, arg), arg);
                    break;
                case "--connect-timeout":
                    connectTimeoutMs = ParsePositiveInt(RequireValue(args, ref i, arg), arg);
                    break;
                case "--format":
                    format = ParseFormat(RequireValue(args, ref i, arg));
                    break;
                case "--quiet":
                case "-q":
                    quiet = true;
                    break;
                default:
                    if (arg.StartsWith('-'))
                    {
                        throw new ArgumentException($"Unknown option '{arg}' for wait command.");
                    }

                    if (endpoint is not null)
                    {
                        throw new ArgumentException("Only one endpoint may be specified for wait.");
                    }

                    endpoint = arg;
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(endpoint))
        {
            throw new ArgumentException("Provide an endpoint in host:port format.");
        }

        var (host, port) = PortProber.ParseEndpoint(endpoint);
        var options = new ReadinessOptions(timeoutMs, initialDelayMs, maxDelayMs, backoffFactor, connectTimeoutMs);
        var poller = new ReadinessPoller();

        Action<int, ProbeResult, TimeSpan>? onAttempt = null;
        if (!quiet && format == OutputFormat.Text)
        {
            onAttempt = (attempt, result, elapsed) =>
            {
                if (!result.IsReachable)
                {
                    Console.Error.WriteLine($"[attempt {attempt}] {endpoint} -> {result.Status} ({elapsed.TotalSeconds:0.0}s elapsed)");
                }
            };
        }

        var readiness = await poller.WaitForReadyAsync(host, port, options, onAttempt, cancellationToken)
            .ConfigureAwait(false);

        Console.WriteLine(ReportFormatter.FormatReadiness(readiness, format));
        return readiness.Ready ? 0 : 1;
    }

    private static int RunListen(string[] args)
    {
        int? portFilter = null;
        var includeUdp = true;
        var connections = false;
        var format = OutputFormat.Text;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (IsHelpFlag(arg))
            {
                PrintUsage();
                return 0;
            }

            switch (arg)
            {
                case "--port":
                    var port = ParsePositiveInt(RequireValue(args, ref i, arg), arg);
                    if (port > 65535)
                    {
                        throw new ArgumentOutOfRangeException(arg, port, "Port must be between 1 and 65535.");
                    }

                    portFilter = port;
                    break;
                case "--tcp-only":
                    includeUdp = false;
                    break;
                case "--connections":
                    connections = true;
                    break;
                case "--format":
                    format = ParseFormat(RequireValue(args, ref i, arg));
                    break;
                default:
                    throw new ArgumentException($"Unknown option '{arg}' for listen command.");
            }
        }

        var inspector = new ListenerInspector();
        var items = connections
            ? inspector.GetActiveConnections(portFilter)
            : inspector.GetActiveListeners(portFilter, includeUdp);

        Console.WriteLine(ReportFormatter.FormatListeners(items, format));
        return 0;
    }

    private static string RequireValue(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length)
        {
            throw new ArgumentException($"Option '{option}' requires a value.");
        }

        index++;
        return args[index];
    }

    private static int ParsePositiveInt(string value, string option)
    {
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0)
        {
            throw new ArgumentException($"Option '{option}' expects a positive integer, got '{value}'.");
        }

        return parsed;
    }

    private static double ParseDoubleAtLeastOne(string value, string option)
    {
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) || parsed < 1.0)
        {
            throw new ArgumentException($"Option '{option}' expects a number >= 1.0, got '{value}'.");
        }

        return parsed;
    }

    private static OutputFormat ParseFormat(string value) => value.ToLowerInvariant() switch
    {
        "text" or "table" => OutputFormat.Text,
        "json" => OutputFormat.Json,
        "markdown" or "md" => OutputFormat.Markdown,
        _ => throw new ArgumentException($"Unsupported format '{value}'. Use text, json, or markdown.")
    };

    private static bool IsHelpFlag(string arg) => arg is "help" or "--help" or "-h";

    private static int UnknownCommand(string command)
    {
        Console.Error.WriteLine($"Unknown command '{command}'.");
        PrintUsage();
        return 2;
    }

    private static void PrintUsage()
    {
        Console.WriteLine(
            """
            portwatch - Cross-platform TCP port diagnostics and readiness CLI

            Usage:
              portwatch probe <host:port> [host:port ...] [--timeout ms] [--count n] [--format text|json|markdown]
              portwatch check <services.json> [--concurrency n] [--count n] [--format text|json|markdown]
              portwatch wait <host:port> [--timeout ms] [--initial-delay ms] [--max-delay ms] [--backoff f] [--connect-timeout ms] [--format text|json|markdown] [--quiet]
              portwatch listen [--port n] [--tcp-only] [--connections] [--format text|json|markdown]
              portwatch --version
              portwatch --help

            Exit codes:
              0  All checks passed / endpoint ready
              1  One or more endpoints unreachable / readiness timeout
              2  Invalid arguments or input file error
            """);
    }
}
