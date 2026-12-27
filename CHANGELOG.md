# Changelog

All notable changes to `portwatch` will be documented in this file.

## [0.1.0] - 2026-12-27

### Added
- `PortWatch.Core` .NET 8 class library with zero runtime NuGet dependencies (`Models`, `PortProber`, `ReadinessPoller`, `ListenerInspector`, `ReportFormatter`).
- `PortWatch.Cli` executable supporting `probe`, `check`, `wait`, and `listen` commands with `text`, `json`, and `markdown` outputs.
- Self-contained xUnit test suite using ephemeral loopback listeners.
- GitHub Actions CI (`ci.yml`) and scheduled maintenance (`maintenance.yml`) workflows.
- Example batch manifest (`examples/services.json`) and community governance files.

### Verification Status
- `NOT EXECUTED LOCALLY (SDK unavailable — CI-pending)`
