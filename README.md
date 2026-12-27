# portwatch

Cross-platform .NET 8 CLI and reusable class library (`PortWatch.Core`) for TCP port diagnostics, endpoint latency probing, service-readiness polling with exponential backoff, local listener inspection, and structured reports.

Zero external runtime NuGet dependencies — built strictly on `System.Net.Sockets`, `System.Net.NetworkInformation`, and `System.Text.Json`.

> **Verification status:** `NOT EXECUTED LOCALLY (SDK unavailable — CI-pending)`
> The .NET 8 SDK is not installed on the authoring workstation. All source code, project files, solution metadata, and xUnit tests were carefully hand-audited and are configured to build, format-check, and test via GitHub Actions on `ubuntu-latest` and `windows-latest`.

## Features

- **`probe`** — Probe one or more `host:port` or `[ipv6]:port` endpoints with multi-sample min/avg/max TCP connect latency.
- **`check`** — Run bounded-concurrency batch checks from a JSON manifest (`examples/services.json`).
- **`wait`** — Poll a service endpoint until it accepts TCP connections, using capped exponential backoff and strict deadlines.
- **`listen`** — Inspect active local TCP/UDP listeners or active TCP connections with optional `--port` filtering.
- **Output formats** — Terminal table (`text`), pretty-printed camelCase `json`, and GitHub-Flavored `markdown`.
- **Deterministic exit codes** — `0` success/ready, `1` unreachable/timeout, `2` invalid CLI args or input error, `130` interrupted (`Ctrl+C`).

## Solution Layout

```text
portwatch/
├── PortWatch.sln
├── .editorconfig
├── src/
│   ├── PortWatch.Core/
│   │   ├── PortWatch.Core.csproj
│   │   ├── Models.cs
│   │   ├── PortProber.cs
│   │   ├── ReadinessPoller.cs
│   │   ├── ListenerInspector.cs
│   │   └── ReportFormatter.cs
│   └── PortWatch.Cli/
│       ├── PortWatch.Cli.csproj
│       └── Program.cs
├── tests/
│   └── PortWatch.Tests/
│       ├── PortWatch.Tests.csproj
│       ├── PortProberTests.cs
│       ├── ReadinessPollerTests.cs
│       └── ReportFormatterTests.cs
└── examples/
    └── services.json
```

## Usage

```bash
# Build and test
dotnet restore
dotnet build --no-restore -c Release
dotnet test --no-build -c Release

# Probe endpoints (supports IPv4, hostnames, and bracketed IPv6)
dotnet run --project src/PortWatch.Cli -- probe 127.0.0.1:8080 [::1]:5432 --count 3 --timeout 1500

# Batch connectivity check with Markdown output
dotnet run --project src/PortWatch.Cli -- check examples/services.json --concurrency 4 --format markdown

# Wait for a local database with exponential backoff
dotnet run --project src/PortWatch.Cli -- wait 127.0.0.1:5432 --timeout 30000 --initial-delay 200 --max-delay 2000 --backoff 1.5

# List active local TCP listeners on port 8080 as JSON
dotnet run --project src/PortWatch.Cli -- listen --port 8080 --tcp-only --format json
```

## Library Example

```csharp
using PortWatch.Core;

var prober = new PortProber();
var result = await prober.ProbeAsync("127.0.0.1", 8080, timeoutMs: 1500, count: 3);
Console.WriteLine($"{result.Name}: {result.Status} avg={result.AvgLatencyMs} ms");

var poller = new ReadinessPoller(prober);
var ready = await poller.WaitForReadyAsync("127.0.0.1", 5432, new ReadinessOptions(TimeoutMs: 10000));
Console.WriteLine(ReportFormatter.FormatReadiness(ready, OutputFormat.Text));
```

## Batch Manifest Format

`PortProber.LoadTargetsFromJson` accepts either a top-level JSON array or an object with a `services` array:

```json
{
  "services": [
    { "name": "local-api", "host": "127.0.0.1", "port": 8080, "timeoutMs": 1500 },
    { "name": "postgres", "host": "127.0.0.1", "port": 5432, "timeoutMs": 2000 }
  ]
}
```

## Testing

All xUnit tests bind ephemeral loopback sockets (`new TcpListener(IPAddress.Loopback, 0)`) and run completely offline with zero external network dependencies.

## License

MIT — Copyright (c) 2026 S. M. Mohiuddin Khan Shiam
