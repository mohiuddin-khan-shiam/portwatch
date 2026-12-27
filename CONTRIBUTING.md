# Contributing

Thank you for contributing to `portwatch`.

## Guidelines

1. Keep `PortWatch.Core` free of external runtime NuGet dependencies.
2. Follow `.editorconfig` formatting conventions (4-space indentation, file-scoped namespaces, sorted `System.*` usings, LF line endings).
3. Keep unit tests offline and deterministic using `TcpListener(IPAddress.Loopback, 0)`.
4. Run locally before opening a pull request:
   - `dotnet restore`
   - `dotnet build --no-restore -c Release`
   - `dotnet test --no-build -c Release`
   - `dotnet format --verify-no-changes`
5. Describe test results honestly in your PR description.
