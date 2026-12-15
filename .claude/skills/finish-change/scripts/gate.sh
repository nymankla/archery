#!/usr/bin/env bash
# The checks a change must pass before it is committed or merged. Stops at the first failure (non-zero exit).
# usage: bash .claude/skills/finish-change/scripts/gate.sh [--integration]
set -u
cd "$(git rev-parse --show-toplevel)" || exit 1

step() { echo "== $1"; }
fail() { echo "GATE FAILED: $1"; [ -n "${2:-}" ] && echo "$2" | rg "\[FAIL\]|error|exceed|> \d+|Failed!|warning|stale|no longer|baseline" | head -20; exit 1; }

step "build (no new warnings; the two known BL0016 JS-interop warnings are allowed)"
out=$(dotnet build Archery.sln --no-incremental 2>&1) || fail "build" "$out"
warnings=$(echo "$out" | rg " warning " | rg -v BL0016 | sort -u)
[ -z "$warnings" ] || fail "build warnings" "$warnings"

step "format"
out=$(dotnet format Archery.sln --verify-no-changes --exclude-diagnostics BL0016 2>&1) || fail "dotnet format (run it without --verify-no-changes to fix)" "$out"

for project in UnitTests Archery.Client.Tests Archery.Mobile.Core.Tests aspire.Web.Tests; do
  step "tests: $project (UnitTests includes the code-health gate; every project the 90 % coverage gate)"
  out=$(dotnet test "$project" --no-build 2>&1) || fail "tests in $project" "$out"
  echo "$out" | rg -o "Passed:\s+\d+" | head -1
done

if [ "${1:-}" = "--integration" ]; then
  step "integration tests (real AppHost on temporary containers; needs Docker or Podman)"
  out=$(dotnet test Tests --no-build 2>&1) || fail "integration tests" "$out"
  echo "$out" | rg -o "Passed:\s+\d+" | head -1
fi

echo "GATE OK"
