# Security Policy

## Supported Versions

| Version | Supported |
| --- | --- |
| `0.1.x` | Yes |

## Reporting a Vulnerability

Please do not open a public GitHub issue for security vulnerabilities.

Instead, report potential issues privately through GitHub Security Advisories on this repository with:
- A concise description of the issue and affected command or class
- Minimal reproduction steps
- Expected vs actual behavior

`portwatch` only initiates TCP connections explicitly requested by the caller and does not store credentials or transmit telemetry.
