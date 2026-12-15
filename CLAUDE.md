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
dotnet test UnitTests --filter "FullyQualifiedName~CodeHealthTests"  # code-health gate alone
dotnet test Tests --filter "FullyQualifiedName~WebTests"
dotnet test UnitTests -p:Threshold=0                    # coverage table without the gate; report in TestResults/
dotnet format Archery.sln --verify-no-changes           # lint; drop the flag to fix
dotnet build Archery.Mobile -f net11.0-android -t:Run   # needs maui-android workload + JAVA_HOME=JDK 21
aspire publish | aspire deploy
```

`Archery.Mobile` has no `Build.0` entries in `Archery.sln`, so the solution builds without the MAUI workload (CI).

Services find each other via Aspire service discovery (`https://apiservice`, `keycloak`), never hardcoded
URLs. Culture defaults to `sv-SE` (`Locale` config key).

## Tests and lint

- Strive for really high test coverage. Every code addition ships with tests in the same change, error paths and
  edge cases included; before changing untested code, add tests for what it does now.
- Lint everything: `dotnet format` clean and no build warnings. `.claude/hooks/verify.sh` runs lint and the fast tests when a Claude turn ends.
- Code health runs as part of the test suite: `UnitTests/CodeHealth` fails the tests on methods over 30 lines or too complex. Split the code; never raise a limit
  or add to its `Baseline`. The `code-health` skill explains the metrics and ranks refactoring candidates.
- Tests run on xunit's VSTest runner (`xunit.v3.mtp-off`), not Microsoft.Testing.Platform, which refuses
  VSTest on .NET 10+ SDKs. Keep `xunit.v3.mtp-off`, not `xunit.v3`, which pulls that platform back in.
- Coverage gate: `dotnet test` on the four fast test projects fails when an assembly they own has under 90 % line
  coverage (`Coverage.props`; generated code and migrations don't count, `--filter` runs aren't measured). Never lower
  the threshold or exclude hand-written code: add tests.
- Coverlet only measures assemblies loaded in the test process, so `aspire.MigrationService` and
  `Archery.Mobile` report nothing, and integration tests don't count toward the API they start.
- `aspire.Web.Tests` (bUnit): components derive from `WebTest`, which runs the real `ArcheryApiClient` on a `FakeApi`;
  an unplanned GET throws. `WebFactory` hosts the whole web app, with only Keycloak and the API swapped out.
- `Tests/TestAppHost.cs` starts the real AppHost once for all integration tests, on empty containers that are removed
  afterwards. Keep it that way: the tests write rows and must never reach the development database.
- `UnitTests/ApiFactory.cs` hosts the real API in-process (test auth, in-memory EF) for endpoint tests;
  `TestDb` simulates PostgreSQL rejecting a save. In-memory EF proves neither SQL translation nor constraints:
  those need `Tests/PostgresPersistenceTests.cs`. `ApiAuthorizationTests` fails on any route left unprotected.

## Build configuration

- Package versions live only in `Directory.Packages.props` (central package management); csprojs list
  names. MAUI is the exception (`VersionOverride="$(MauiVersion)"`).
- C# 15 (the .NET 11 default): use union types (`public union Pet(Cat, Dog);`, matched with an exhaustive
  `switch`) where they make code simpler, such as a value that is one of a few known cases. Don't rewrite working
  code only to use them, and check JSON serialization before a union reaches the `Archery.Client` wire types.
- Always put braces around the body of `if`, `else`, `for`, `foreach`, `while`, `do`, `using` and `lock`, even
  when it is a single line (IDE0011). A method whose body fits on one line uses `=>`, any longer one a block body
  (IDE0022), and every member and type states its access modifier (IDE0040). The build enforces these in `.cs`
  files and `dotnet format` fixes them; Razor `@code` blocks aren't checked, so follow the same rules there by hand.
- `Directory.Build.props` turns on `AnalysisLevel=latest-recommended` + `EnforceCodeStyleInBuild`;
  rule tuning is in `.editorconfig`. Keep new code warning-free; log via `[LoggerMessage]` (CA1848).

## Cross-cutting rules

- `Archery.Client` is the wire contract: the API binds and returns its types (mapped in
  `aspire.ApiService/Contracts/ContractMapping.cs`) and uses its enums via `WireEnums.props`.
- Registrations, results and attendance belong to a member **or** a guest (two nullable ids on the wire and in
  the database). Read the pair with `row.ToParticipant()` (union `Participant`, `Archery.Client/Participant.cs`) and
  write it back from `who.MemberId` / `who.ExternalParticipantId`; never branch on `MemberId.HasValue`.
- Enums cross the wire as **integers** (no `JsonStringEnumConverter`) and are stored as strings: never
  reorder or rename them (`Archery.Client/Models/ArcheryModels.cs`).
- Services return the union `Result<T>` (`Infrastructure/Result.cs`): `new Success<T>(value)`, `new Invalid(...)`
  (expected domain failure, `400 {"errors":[...]}`) or `new NotFound(...)` (404). Nothing returns 409.

## Package pins to revisit on the next Aspire update

.NET 11 and Aspire 17.0. The Aspire CLI must match the packages' major version: the AppHost gets its
dashboard and orchestrator from the CLI bundle (`aspire update --self`).

- `Archery.Data` references `Microsoft.EntityFrameworkCore.Relational` directly so every project gets the central
  EF Core patch version; Npgsql only asks for 11.0.0.
- `aspire.Web` and `aspire.ApiService` pin `Microsoft.Bcl.Cryptography` past a vulnerable version.
