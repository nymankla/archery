---
name: simpler-design
description: Review code in this repo for complexity a metric can't see - one choice modelled several times, nullable pairs and tuples that should be a union, flags that only make sense together, null-forgiving `!` and `?? []` silencing the compiler, stringly-typed values, logic in the wrong layer, comments explaining what instead of why - and propose small, tested simplifications that follow this repo's CLAUDE.md rules. Use when asked to simplify, clean up, reduce complexity, find over-engineering or unnecessary code, make code more readable or safer, or where unions would help. Proposes first; changes code only when the user picks a proposal. Complements code-health, which measures size and branching.
---

`code-health` measures size and branching. This skill looks at **shape**: code that is short and flat can still let wrong states be written, or say one thing three ways. Read the code; never propose from a grep hit alone.

## 1. Scope

Ask what to look at if the request doesn't say: the current diff (`git diff main...`), one project, or the whole repo. For the whole repo, start with the projects that have the most logic: `aspire.ApiService/Services`, `aspire.Web/Components/Pages`, `Archery.Mobile.Core/ViewModels`, `Archery.Client`.

## 2. Look for these patterns

Each has a search to start from and a fix that already exists in this repo. Copy that fix rather than inventing another.

| Smell | Start with | Simpler shape | Example in the repo |
|---|---|---|---|
| A value that is one of a few cases, each with its own data, held in nullable fields or a tuple | `rg "\(\w+\? \w+, \w+\? \w+\)"`, pairs of `X? a; Y? b;` | A C# 15 `union`, read with patterns | `Result<T>`, `ApiResult<T>` (`aspire.Web/ApiResult.cs`) |
| Flags that only make sense together (`loading` + `loadError` + `data == null`) | `rg "bool (loading\|saving\|busy)"`, `== null && \w+Error is null` | One state union, rendered with one `switch` | `LoadState<T>` (`aspire.Web/LoadState.cs`) |
| "Exactly one of these ids" handled at every use | `rg "HasValue \?\|\?\? \w+Id \?\? Guid.Empty\|Id!\.Value"` | Convert once at the edge, pass the union | `Participant` (`Archery.Client/Participant.cs`) |
| The same choice modelled more than once (enum here, private enum there, strings in markup) | `rg "enum \w+"` and `rg '"(member\|external\|paid\|...)"'` | One shared enum in the lowest project that both use | `ParticipantKind` in `Archery.Client` |
| A method returning "list of errors, empty means OK" plus side effects | `IReadOnlyList<string> Try` | Return an outcome union; count in one place | `RowOutcome` (`SpreadsheetImport.cs`) |
| `object` / `Func<T, object?>` where a few types are meant | `rg "object\?"` | A union of the allowed types, so others fail the build | `SortKey` (`aspire.Web/Sorting/SortKey.cs`) |
| `!`, `?? []`, `?? Guid.Empty` silencing the compiler | `rg "!\.|\?\? \[\]|\?\? Guid\.Empty"` | Make the type say it: non-null after a pattern match, or a union case | `OnSuccess` instead of `loaded ?? []` after a null check |
| Identical blocks in several pages or view models | `code-health`'s duplicate list | A shared component, helper or base method, only when the copies must change together | `LoadFailure.razor`, `SpreadsheetImport` |
| Logic in the wrong layer | Endpoints with more than a call and `ToHttpResult`; Razor `@code` with rules; Mobile Views with logic | Services (API), `Archery.Client` (shared by Web and Mobile), `Archery.Mobile.Core` (testable) | `aspire.ApiService/CLAUDE.md` |
| Comments that restate the code | Read them | Delete, or replace with the reason | Keep "why" comments such as the date race in `TrainingAttendance.LoadAttendance` |
| Dead code | `node .claude/skills/code-health/scripts/unused.js .` | Delete it and its tests | |

When a union fits, check the repo's rules first (root `CLAUDE.md`): use unions where they make code simpler, don't rewrite working code only to use them, and never let one become a wire type without a JSON test. Known traps:

- A union is a struct: `default` holds no case. Initialise fields (`= new Loading()`), and give members that must return something a clear exception for the empty case.
- Its built-in `Value` is the **case object**, not the payload; read payloads with patterns (`is Success<T>(var v)`).
- Nullable value types don't convert to a case: add a conversion or overload (`SortKey`), or a nullability warning appears.
- A switch statement over a union isn't seen as complete by flow analysis; a switch expression is.
- `?:` with `null` and a union needs a cast: `x is null ? null : (Participant?)Participant.Of(...)`.

## 3. Judge before proposing

Propose a change only if it does at least one of these: makes a wrong state impossible to write, removes a real duplicate, removes code, or moves logic where it can be tested. Leave alone:

- Wire types (`Archery.Client/Models`) and entities (`Archery.Data/Models`), which look alike on purpose; the API must never bind entities.
- Plain enums without per-case data: an enum is already the right tool.
- Long but flat configuration (`OnModelCreating`, `MauiProgram`).
- Anything whose only gain is a style preference the analyzers don't enforce.

## 4. Report, then change only what the user picks

1. One line per finding: smell, clickable `file:line`, what goes wrong today (a concrete wrong state or a real bug, if there is one), the simpler shape, and its size (files touched).
2. Rank by safety gain first, then by code removed. Say which findings depend on each other (`ApiResult` came before `LoadState`).
3. Recommend where to start, and offer to open one GitHub issue per finding.

For each change the user picks: its own branch, tests for the current behaviour first when the code is untested, then the change, then the `finish-change` checklist. One finding per pull request.
