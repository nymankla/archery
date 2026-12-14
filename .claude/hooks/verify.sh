#!/usr/bin/env bash
# Stop hook: lints and tests the working tree when C#/Razor code changed since the last clean pass.
# Exit 2 sends the message back to Claude, so a failure gets fixed before the turn ends.
set -u
cd "${CLAUDE_PROJECT_DIR:-.}" || exit 0

input=$(cat)
changed=$(git status --porcelain --untracked-files=all 2>/dev/null | cut -c4- | rg '\.(cs|razor)$')
[ -z "$changed" ] && exit 0

# Skip work already verified, so a turn that touched no code doesn't rerun everything.
stamp="$(git rev-parse --git-dir)/claude-verify-stamp"
state=$( { git diff HEAD 2>/dev/null; echo "$changed" | xargs -d '\n' cat 2>/dev/null; } | sha1sum | cut -d' ' -f1)
[ "$(cat "$stamp" 2>/dev/null)" = "$state" ] && exit 0

fail() {
  # Already retried once this turn: report it rather than loop.
  if echo "$input" | rg -q '"stop_hook_active"\s*:\s*true'; then
    echo "{\"systemMessage\": \"verify hook still failing: $1\"}"
    exit 0
  fi
  echo "verify hook: $1" >&2
  echo "$2" | tail -40 >&2
  exit 2
}

# BL0016 has no automatic fix and needs a decision per call site; the build still reports it.
# Remove the exclusion once FileDownloader and AuthSessionManager handle JS interop failures.
out=$(dotnet format Archery.sln --verify-no-changes --exclude-diagnostics BL0016 2>&1) \
  || fail "dotnet format found problems; run 'dotnet format Archery.sln'" "$out"

for project in UnitTests Archery.Client.Tests Archery.Mobile.Core.Tests aspire.Web.Tests; do
  out=$(dotnet test "$project" 2>&1) || fail "tests failed in $project" "$out"
done

echo "$state" > "$stamp"

# Once per state: production code changed but no test did.
production=$(echo "$changed" | rg -v '(^|/)(Tests|UnitTests|[^/]*\.Tests)/')
tests=$(echo "$changed" | rg '(^|/)(Tests|UnitTests|[^/]*\.Tests)/')
if [ -n "$production" ] && [ -z "$tests" ]; then
  echo "verify hook: lint and tests pass, but production code changed with no test changes. Add tests for the new behavior, or say why none are needed:" >&2
  echo "$production" >&2
  exit 2
fi
exit 0
