# Project Identity — `portwatch`

- **Name:** `portwatch`
- **Language:** C# / .NET 8 (zero external runtime NuGet dependencies)
- **Category:** Networking Diagnostics / Infrastructure Readiness / CLI & Reusable Library
- **License:** MIT (`2026 S. M. Mohiuddin Khan Shiam`)
- **Primary Maintainer:** S. M. Mohiuddin Khan Shiam
- **Core Capabilities:**
  - Asynchronous TCP endpoint probing with configurable timeouts and multi-sample latency stats (min/avg/max)
  - Bounded-concurrency batch connectivity checks from `services.json` (array or wrapped object)
  - Service-readiness polling (`wait`) with exponential backoff, connect timeouts, and deadline enforcement
  - Local TCP/UDP listener and active TCP connection inspection via `System.Net.NetworkInformation`
  - Structured reporting in terminal table, camelCase JSON, and Markdown formats with deterministic exit codes
- **Test Framework:** xUnit (self-contained loopback `TcpListener(IPAddress.Loopback, 0)` tests)
- **Supported Runtime:** .NET 8.0 SDK (`net8.0`)
- **Local Verification Status:** `NOT EXECUTED LOCALLY (SDK unavailable — CI-pending)`
