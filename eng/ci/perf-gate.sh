#!/usr/bin/env bash
# The speed gate of a pull request (T35.09.01, FR-NFR-070): measures the changed code and the code before the change on the same computer and compares them.
#
#   bash eng/ci/perf-gate.sh <folder of the base> <file with the changed paths> [--label <label>]... [--description <file>]
#
# Run it in the root of the changed repository. The base is another checkout, for example `git worktree add ../base main`; the paths come from
# `git diff --name-only main...HEAD`. The results go to artifacts/perf-gate, with a summary in summary.md.
#
#   1. eng/benchmark-areas.json says which benchmarks run the changed code. Without any the gate passes.
#   2. Both sides run them in quick mode (at most 10 minutes each, FR-NFR-024).
#   3. `powersharp-bench gate` compares: more than 10% more time, with significance, or more than 2% more allocation is a regression.
#   4. What regressed is measured once more on both sides, in the other order, and only what regresses again fails. The limits are the same: this takes out
#      what another program on the computer did to one of the runs, not what the change did.
#
# Both sides are measured here and now because the hosted runners have different processors: results of another run differ by more than 10% without any change.
#
# Exit codes: 0 passed, 1 regression, or a run that did not fit into its 10 minutes, 2 usage error; other codes come from a build. Written for bash 3.2.
set -u -o pipefail
if [ $# -lt 2 ] || [ ! -d "$1" ] || [ ! -f "$2" ]; then
  echo "usage: perf-gate.sh <folder of the base> <file with the changed paths> [--label <label>]... [--description <file>]" >&2
  exit 2
fi

base="$(cd "$1" && pwd)"
changed="$2"
shift 2
out="$PWD/artifacts/perf-gate"
project="benchmarks/PowerSharp.Benchmarks"
rm -rf "$out"
mkdir -p "$out"

bench() { # <root> <arguments>: runs the benchmarks of a checkout from its own root, where it finds its files
  local root="$1"
  shift
  (cd "$root" && dotnet "$project/bin/Release/net10.0/PowerSharp.Benchmarks.dll" "$@")
}

measure() { # <root> <file with IDs> <output folder>
  local filters=() id
  while IFS= read -r id; do filters+=(--filter "$id"); done < "$2"
  bench "$1" run --quick "${filters[@]}" --out "$3" > "$3.log" 2>&1
  local status=$?
  cat "$3.log"
  return $status
}

fail() {
  echo "error: $1"
  exit "$2"
}

echo "== build the change"
dotnet build "$project" -c Release || exit $?
bench "$PWD" select --changed "$changed" > "$out/selected.txt" || exit $?
count=$(wc -l < "$out/selected.txt" | tr -d ' ')
if [ "$count" = 0 ]; then
  echo "No benchmark runs the changed files. The gate passes." | tee "$out/summary.md"
  exit 0
fi

echo "== build the base"
(cd "$base" && dotnet build "$project" -c Release) || exit $?

echo "== measure $count benchmarks"
measure "$base" "$out/selected.txt" "$out/base" || fail "the quick run of the base did not finish" 1
measure "$PWD" "$out/selected.txt" "$out/change" || fail "the quick run of the change did not finish" 1
bench "$PWD" gate "$out/base/results.json" "$out/change/results.json" "$@" --regressions "$out/regressions.txt" > "$out/summary.md"
status=$?
cat "$out/summary.md"
if [ "$status" -ne 1 ]; then
  exit "$status"
fi

echo "== measure what regressed once more"
measure "$PWD" "$out/regressions.txt" "$out/change-again" || fail "the second run of the change did not finish" 1
measure "$base" "$out/regressions.txt" "$out/base-again" || fail "the second run of the base did not finish" 1
bench "$PWD" gate "$out/base-again/results.json" "$out/change-again/results.json" "$@" > "$out/again.md"
status=$?
cat "$out/again.md"
{
  echo
  echo "# Second measurement, which decides"
  echo
  cat "$out/again.md"
} >> "$out/summary.md"
if [ "$status" -eq 1 ]; then
  grep '| Regression |' "$out/again.md" | sed 's/^/FAIL: /'
fi
exit "$status"
