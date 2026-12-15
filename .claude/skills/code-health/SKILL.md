---
name: code-health
description: Measure this repo's code health - method length, cyclomatic and cognitive complexity, nesting, parameter counts, type and file size, the @code blocks of Razor pages, copies across files, and dead code (declarations nothing uses, or only tests use) - and report ranked refactoring opportunities. Use when asked about code health, code quality, complexity, long methods, hotspots, technical debt, dead or unused code, "code stinks" or refactor candidates, or when CodeHealthTests fails. Read-only - it changes no code unless the user then asks for a refactor.
---

Measure, read the hotspots, recommend. Don't change code in this skill: refactors are a follow-up the user picks.

The metrics live in one place: `UnitTests/CodeHealth/CodeMetrics.cs` (Roslyn, syntax only). `CodeHealthTests` uses them as a gate in every `dotnet test UnitTests`, and so in the Stop hook. This skill uses the same code for the full report.

## 1. Measure

```bash
r='<scratchpad>/code-health.json'
ARCHERY_CODE_HEALTH_REPORT="$r" dotnet test UnitTests --filter "FullyQualifiedName~CodeHealthTests"
node .claude/skills/code-health/scripts/summarize.js "$r"
node .claude/skills/code-health/scripts/unused.js .
```

Give the report an absolute Windows path (`C:/...`). The test writes it before asserting, so it is there even when the gate fails.

The report has every method (`lines`, `cc`, `cognitive`, `nesting`, `parameters`, `awaits`, `file:line`), type (lines, members, fields, largest constructor), file (lines, code lines) and duplicated 10-line block across production files. The area is the project; `Tests`, `UnitTests` and `*.Tests` count as tests.

Not measured: Razor markup, EF migrations, and top-level statements (`Program.cs`, `AppHost.cs`). A Razor `@code` block is measured as a class named after the component, on the lines of the `.razor` file.

`unused.js` is a text search, not a compiler: it lists non-private production declarations (types, members, enum values, Razor components without `@page`) whose name appears nowhere else, and those only tests use. It skips what a framework finds on its own: overrides, `[Parameter]`/`[Fact]`/`[ObservableProperty]`/`[RelayCommand]` members, wire types and entities, static extension classes (their methods are checked instead), interface implementations, Android activities, and enum values listed through `Enum.GetValues`. Private members are the build's job (IDE0051 / IDE0052 are warnings).

## 2. Judge

Only production code drives recommendations; give tests one line.

| Metric | What it counts | Good | Acceptable = limit |
|---|---|---|---|
| Method lines | The declaration, signature to closing brace | 1-15 | 16-30 |
| Cyclomatic | 1 + each `if`, loop, `case`, switch arm, `catch`, `?:`, `&&`, `\|\|`, `??`, `?.` | 1-5 | 6-10 |
| Cognitive | Each branch or loop costs 1 plus its nesting depth; `else` and each run of `&&` / `\|\|` cost 1 | 1-5 | 6-15 |
| Nesting | Deepest control flow; the method body is 0, so an `if` in a loop is 2. Lambda bodies don't count | 0-1 | 2 |
| Parameters | Declared parameters; constructors aren't gated | 0-3 | 4 |
| Type size | Lines of one type declaration | < 200 | 200-500 |
| Duplication | Production lines in a 10-line block that also appears elsewhere | 0 % | up to 3 % |

Above "acceptable" the build's gate fails, except for the methods in `Baseline` in `CodeHealthTests`. Those were over when the gate was added and may not get worse. **Never raise a limit or add a baseline entry to let new code in**: split the code. Ways out, in order: guard clauses for nesting, a well-named method for length and complexity, a small record for parameters that travel together, a new type for size.

Name anything that fails the gate first, then the baseline methods, which are the refactoring candidates. Compare with earlier runs:

| When | Methods | Max lines | Max cc | Max cognitive | Max nesting | In the baseline | Duplication |
|---|---|---|---|---|---|---|---|
| Gate added (Dec 2026) | 498 | 144 (`OnModelCreating`) | 29 (`GetDashboardAsync`) | 25 (`MemberService.ImportAsync`) | 3 | 32 | 1.2 % |
| Member import split up (Dec 2026) | 506 | 144 (`OnModelCreating`) | 29 (`GetDashboardAsync`) | 19 (`ArcheryApiErrors.Parse`) | 3 | 30 | 1.0 % |
| Competition and guest imports split up (Dec 2026) | 519 | 144 (`OnModelCreating`) | 29 (`GetDashboardAsync`) | 19 (`ArcheryApiErrors.Parse`) | 3 | 28 | 1.0 % |
| Union refactors: `Result`, page load state, participants (Dec 2026) | 550 | 144 (`OnModelCreating`) | 29 (`GetDashboardAsync`) | 19 (`ArcheryApiErrors.Parse`) | 3 | 23 | 1.2 % |
| Code-health findings: API errors, dashboard, token refresh, mobile filters, EF model, MAUI setup (Dec 2026) | 587 | 44 (`ArcheryAuthService.GetAccessTokenAsync`) | 10 (`SortKey.CompareValues`) | 8 (`ResultEditViewModel.ScoreError`) | 2 | 12 | 0.9 % |
| Braces, `=>` and access-modifier rules enforced; methods they pushed over split (Dec 2026) | 602 | 40 (`MauiOidcBrowser.InvokeAsync`) | 10 (`SortKey.CompareValues`) | 8 (`ResultEditViewModel.ScoreError`) | 2 | 7 | 0.9 % |
| Last exemptions refactored: guests, training history, sign-in, API client, export, telemetry (Dec 2026) | 608 | 30 (`BaseViewModel.RunAsync`) | 10 (`SortKey.CompareValues`) | 8 (`ResultEditViewModel.ScoreError`) | 2 | 0 | 0.9 % |

## 3. Read before recommending

Open every method in the top six by cognitive complexity and by length; never recommend from numbers alone. For each, name a concrete change that keeps the behaviour, and the tests that hold it:

- **Imports.** All three share `SpreadsheetImport` (row loop, counting and row numbers): each row's `Import` returns the union `RowOutcome` (`RowAdded`, `RowUpdated`, `RowRejected`). Each has an import class (one run) and a row record (one parsed row). Keep the rule that a row matching several records is a row error.
- **Long but flat.** `ArcheryDbContext.OnModelCreating` and `MauiProgram.CreateMauiApp` are straight configuration: low risk, so rank them below a short method with deep branching. Splitting the model configuration must leave `dotnet ef migrations has-pending-model-changes --project Archery.Data` clean.
- **High cyclomatic, low cognitive.** `DashboardService.GetDashboardAsync` mostly counts `??` defaults and lambdas in queries. It is long rather than tangled. Every arm of a switch expression counts too, so an exhaustive `switch` over a union adds cyclomatic points while staying flat: split it off (as `SortKey.CompareValues`) rather than read it as tangled.
- **EF queries.** In-memory EF proves neither SQL translation nor constraints. A refactor that changes a query needs `Tests/PostgresPersistenceTests.cs` or a run against PostgreSQL.
- **Copies that are deliberate.** `Archery.Client/Models` (wire types) and `Archery.Data/Models` (entities) look alike on purpose: the API must never bind or return entities. Don't suggest merging them.
- **Layers.** Logic in an endpoint belongs in `Services/`. Logic shared by Web and Mobile belongs in `Archery.Client`, which must stay trimmable and free of ASP.NET. Mobile logic goes in `Archery.Mobile.Core`, where it can be tested.
- **Dead code.** Confirm each `unused.js` line with `rg -n '\bName\b'` across `*.cs`, `*.razor`, `*.xaml` and `*.json` (XAML bindings and config keys are text too) before calling it dead. Something only tests use is dead in production unless it is a deliberate seam; say which. Deleting it also deletes its tests.
- **Untested code.** `Archery.Mobile` and `aspire.MigrationService` have no unit tests, and coverage reports nothing for them. Say so when recommending a change there, and rank it lower or propose moving the logic somewhere testable first.

## 4. Report

1. A short verdict, and first anything that fails the gate.
2. The production scorecard per metric, with one line for tests.
3. Ranked refactoring opportunities, each with a clickable `file:line`, its numbers, the change and the tests that cover it.
4. Dead-code candidates you confirmed, with what uses them now (nothing, or only tests).
5. Say that a refactor is done only when the `finish-change` checklist passes, and that its `Baseline` entry is then lowered or removed (the gate fails on an entry that is no longer needed).
6. The path of the report, for a later run to compare with. When a refactor lands, add a row to the table above.
