## Summary

Describe what changed and why.

## Verification

- [ ] `dotnet restore PortWatch.sln`
- [ ] `dotnet build PortWatch.sln --no-restore -c Release`
- [ ] `dotnet test PortWatch.sln --no-build -c Release`
- [ ] `dotnet format PortWatch.sln --verify-no-changes --no-restore`

## Notes

- Zero external runtime NuGet dependencies preserved? (Yes / No)
- Offline loopback tests maintained? (Yes / No)
