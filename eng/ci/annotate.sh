#!/usr/bin/env bash
# Runs a command of a workflow step and, when it fails, repeats its error lines as an annotation and in the job summary.
#
#   bash eng/ci/annotate.sh <command> [arguments]
#
# Logs of GitHub Actions can be read only after signing in; annotations can be read by everybody through the public API
# (/check-runs/{job}/annotations). Without this a failed step says no more than "Process completed with exit code 1".
# The output and the exit code of the command stay as they are. The error lines are the ones of MSBuild and the .NET tools, of cargo and
# clippy (with their place), of the powersharp tools and of the test platform; without any, the end of the output is shown.
# Written for bash 3.2, which macOS has.
set -u
if [ $# -eq 0 ]; then
  echo "usage: annotate.sh <command> [arguments]" >&2
  exit 2
fi

log="$(mktemp "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/step.XXXXXX")"
trap 'rm -f "$log"' EXIT
"$@" 2>&1 | tee "$log"
status=${PIPESTATUS[0]}
if [ "$status" -eq 0 ]; then
  exit 0
fi

# Colors off, line ends of Windows off.
clean() {
  sed -E $'s/\x1b\\[[0-9;]*[A-Za-z]//g; s/\r$//' "$log"
}

errors="$(clean | awk '
  /^(##|::)/ { next }
  /(^|[ :])error( [A-Z]+[0-9]+)?:/ || /^error(\[E[0-9]+\])?[: ]/ || /^(failed|FAILED|FAIL|DIFFERENT|CRASHED)[: ]/ || /^not ok / || /^Unhandled exception/ || /panicked at/ || /^SMOKE .*FAIL/ || /^Build\.cs .*failed/ {
    if (!seen[$0]++ && ++count <= 40) { print substr($0, 1, 400); place = 3; message = /^failed / ? 5 : 0 }
    next
  }
  # The message of a failed test follows it.
  message > 0 { message--; if (/[^ ]/) print substr($0, 1, 400); next }
  # The place of an error of the Rust compiler follows it.
  place > 0 && /^ *--> / { print; place = 0; next }
  place > 0 { place-- }
')"
if [ -z "$errors" ]; then
  errors="$(clean | grep -v '^[[:space:]]*$' | tail -n 25 | cut -c 1-400)"
fi

# An annotation holds about 4,000 characters.
errors="$(printf '%s' "$errors" | head -c 3500)"
message="${errors//'%'/%25}"
message="${message//$'\r'/%0D}"
message="${message//$'\n'/%0A}"
printf '::error title=Exit code %s::%s\n' "$status" "$message"
if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
  {
    echo "### Failed with exit code $status"
    echo
    echo '```text'
    printf '%s\n' "$errors"
    echo '```'
  } >> "$GITHUB_STEP_SUMMARY"
fi
exit "$status"
