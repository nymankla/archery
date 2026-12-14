# CLAUDE.md

Archery club management (members, fees, competitions, results, guests). .NET 11 Aspire app: minimal-API
backend, Blazor Server frontend, PostgreSQL/Keycloak, plus a MAUI Android client. Project-specific
notes live in each project's own CLAUDE.md.

## Commands

```bash
dotnet run --project aspire.AppHost                     # whole stack; dashboard URL in output (~https://localhost:17034)
dotnet build Archery.sln
dotnet test Archery.sln                                 # unit + integration; integration needs Docker/Podman
dotnet test UnitTests                                   # fast, no containers
dotnet test Tests --filter "FullyQualifiedName~WebTests"
dotnet test Archery.sln --collect:"XPlat Code Coverage"  # coverage; one cobertura report per test project
dotnet format Archery.sln --verify-no-changes           # lint; drop the flag to fix
dotnet build Archery.Mobile -f net11.0-android -t:Run   # needs maui-android workload + JAVA_HOME=JDK 21
aspire publish | aspire deploy
```

`Archery.Mobile` has no `Build.0` entries in `Archery.sln`, so the solution builds without the MAUI workload (CI).

Services find each other via Aspire service discovery (`https://apiservice`, `keycloak`), never hardcoded
URLs. Culture defaults to `sv-SE` (`Locale` config key).

## Tests and lint

- Every code addition ships with tests in the same change; keep coverage high. Lint everything: `dotnet format`
  clean and no build warnings. `.claude/hooks/verify.sh` runs lint and the fast tests when a Claude turn ends.
- Tests run on xunit's VSTest runner (`xunit.v3.mtp-off`), not Microsoft.Testing.Platform, which refuses
  VSTest on .NET 10+ SDKs. Keep `xunit.v3.mtp-off`, not `xunit.v3`, which pulls that platform back in.
- Coverlet only measures assemblies loaded in the test process, so `aspire.Web`, `aspire.MigrationService`
  and `Archery.Mobile` report nothing, and integration tests don't count toward the API they start.
- `UnitTests/ApiFactory.cs` hosts the real API in-process (test auth, in-memory EF) for endpoint tests;
  `TestDb` simulates PostgreSQL rejecting a save. In-memory EF proves neither SQL translation nor constraints:
  those need `Tests/PostgresPersistenceTests.cs`. `ApiAuthorizationTests` fails on any route left unprotected.

## Build configuration

- Package versions live only in `Directory.Packages.props` (central package management); csprojs list
  names. MAUI is the exception (`VersionOverride="$(MauiVersion)"`).
- `Directory.Build.props` turns on `AnalysisLevel=latest-recommended` + `EnforceCodeStyleInBuild`;
  rule tuning is in `.editorconfig`. Keep new code warning-free; log via `[LoggerMessage]` (CA1848).

## Cross-cutting rules

- `Archery.Client` is the wire contract: the API binds and returns its types (mapped in
  `aspire.ApiService/Contracts/ContractMapping.cs`) and uses its enums via `WireEnums.props`.
- Enums cross the wire as **integers** (no `JsonStringEnumConverter`) and are stored as strings: never
  reorder or rename them (`Archery.Client/Models/ArcheryModels.cs`).
- Expected domain failures return `400 {"errors":[...]}` via `Result<T>`; `Result<T>.NotFound` gives 404.
  Nothing returns 409.

## .NET 11 RC workarounds (remove on .NET 11 GA / next Aspire)

Targets .NET 11 RC3 (SDK pinned in `global.json`); Aspire 13.6 is built against .NET 10.

- `Archery.Data` references `Npgsql.EntityFrameworkCore.PostgreSQL` directly, or Aspire resolves the
  EF Core 10 provider. Keep it on the EF Core line. GA swap: edit the RC3 group in `Directory.Packages.props`.
