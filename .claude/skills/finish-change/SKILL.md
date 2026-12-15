---
name: finish-change
description: The checklist that ends every code change in this repo - build without new warnings, format, the four fast test projects with the code-health and coverage gates, integration tests when the API or data changed, a test that fails on the old code, and the CLAUDE.md files - run as one script that stops at the first failure. Use before committing, before opening or merging a pull request, when asked whether a change is done, ready or safe to merge, and after any refactor. Never merge, push to main or report a change as done while it fails.
---

A change is done when this checklist passes, not when the code compiles. The Stop hook (`.claude/hooks/verify.sh`) runs part of it, but it skips work it has already seen and only reports: it is no gate for merging.

## 1. Run the gate

```bash
bash .claude/skills/finish-change/scripts/gate.sh                 # every change
bash .claude/skills/finish-change/scripts/gate.sh --integration   # API, data, migrations, AppHost or auth changed
```

It stops at the first failure: a build warning other than the two known BL0016 ones, `dotnet format`, or a failing test project. **A failure means stop**: fix it and run the whole gate again. Never chain a merge after it with `;` or ignore its exit code; use `&&`, or read `GATE OK` first.

What usually fails, and the fix (never the workaround):

- **Code health** (`CodeHealthTests`): a method over 30 lines, cyclomatic 10, cognitive 15, nesting 2 or 4 parameters. Split it. Never raise a limit or add or raise a `Baseline` entry. When a baseline method comes back within the limits, the gate fails until its entry is removed: remove it.
- **Coverage** (under 90 % lines in an assembly): add tests for the new code's error paths, don't exclude it.
- **A nullability warning at a union conversion** (CS8604): a nullable value reached a union case. Give the union, or the method taking it, an overload for the nullable type (see `SortKey`, `SortState.Add`).
- **Format**: run `dotnet format Archery.sln` and look at what it changed.

## 2. Check what the gate can't

- **Tests that prove the change.** New behaviour and fixed bugs need a test that fails on the old code. Check it: set the old file aside (`git stash push -- <file>` or `git diff <file> > patch; git checkout <file>`), run that one test, see it fail, restore. A pure refactor needs no new tests if the existing ones cover the paths; say which.
- **Integration** (`--integration`): when queries, constraints, migrations, `TestAppHost` or the AppHost changed. In-memory EF proves neither SQL translation nor constraints.
- **The wire contract**: `Archery.Client` types and enums are what Web, Mobile and the API share. Enums stay integers and are never reordered or renamed; a union never becomes a JSON type without a serialization test.
- **Docs**: update the CLAUDE.md that describes the area (root, `aspire.ApiService/`, `aspire.Web/`, ...) when a convention changed; update the `code-health` history table after a refactor that moves its numbers.
- **The running app**, for UI changes the tests can't see (layout, focus, a real slow API): use the `run` skill, and say plainly when you didn't.

## 3. Commit, pull request, merge

- Branch first; `main` is protected. One issue or concern per branch, its PR saying `Closes #N`.
- The PR body lists what changed, any behaviour change, and the checks with their numbers, marked as local (the repo has no CI). List what was not run.
- Merge only when the user asked for it in this conversation, and only after `GATE OK` on the branch's final commit: `gh pr merge <branch> --merge --admin --match-head-commit "$(git rev-parse HEAD)"`. Then delete the branch locally and on GitHub and pull `main`.
- If `main` turns out broken after a merge, fix it first, on its own small branch, before anything else.
