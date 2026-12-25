#!/usr/bin/env bash
# Runs a command of a workflow step and, when it fails, repeats its error lines as an annotation and in the job summary.
#
#   bash eng/ci/annotate.sh <command> [arguments]
#
# Logs of GitHub Actions can be read only after signing in; annotations can be read by everybody through the public API
# (/check-runs/{job}/annotations). Without this a failed step says no more than "Process completed with exit code 1".
# The output and the exit code of the command stay as they are. The error lines are the ones of MSBuild and the .NET tools, of cargo and
# clippy (with their place), of the powersharp tools and of the test platform; without any, the end of the output is shown.
# A report of a sanitizer (address, leak, thread) gets annotations of its own, as many as it needs up to eight, and is whole in the summary.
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

# The reports of the sanitizers, from the line with ERROR to the SUMMARY, below the program that made them. A frame is its number, function
# and place. Those of the standard library say nothing about a leak and are left out, unless a stack has no others.
reports="$(clean | awk -v root="${GITHUB_WORKSPACE:-}/" '
  function end_stack(   i) {
    if (kept == 0) for (i = 1; i <= hidden && i <= 4; i++) print hide[i]
    if (kept > 12) print "    (" kept - 12 " more)"
    kept = 0; hidden = 0
  }
  /^ +Running / || /^xtask: / { program = $0; sub(/^ +/, "", program) }
  !inside && (/^==[0-9]+==ERROR: / || /^WARNING: ThreadSanitizer: /) { inside = 1; if (program != "") print substr(program, 1, 300) }
  !inside || /^=*$/ || /^ *$/ { next }
  /^ *#[0-9]+ / {
    frame = $0
    sub(/0x[0-9a-f]+ (in )?/, "", frame)
    sub(/ \(BuildId: [0-9a-f]*\)$/, "", frame)
    gsub(/::h[0-9a-f][0-9a-f][0-9a-f][0-9a-f][0-9a-f][0-9a-f][0-9a-f][0-9a-f]+/, "", frame)
    if (length(root) > 1 && (at = index(frame, root))) frame = substr(frame, 1, at - 1) substr(frame, at + length(root))
    if (length(frame) > 260) {
      place = frame
      sub(/^.* /, "", place)
      frame = substr(frame, 1, 160) " ... " substr(place, length(place) > 95 ? length(place) - 94 : 1)
    }
    if (frame ~ /\/library\/(alloc|core|std|test|panic_unwind)\/|\/compiler-rt\/|\/(asan|lsan|tsan|sanitizer)_[a-z_]*\.cpp/) hide[++hidden] = frame
    else if (++kept <= 12) print frame
    next
  }
  { end_stack(); print substr($0, 1, 400) }
  /^SUMMARY: / { inside = 0 }
  END { end_stack() }
')"
if [ -n "$reports" ]; then
  # GitHub shows ten errors of a step at most, and about 4,000 characters of each.
  printf '%s\n' "$reports" | awk '
    function show() {
      if (++shown > 8) return
      gsub(/%/, "%25", text); gsub(/\n/, "%0A", text)
      printf "::error title=Sanitizer report, part %d::%s\n", shown, text
    }
    length(text) + length($0) > 3400 { show(); text = "" }
    { text = text (text == "" ? "" : "\n") $0 }
    END { show(); if (shown > 8) printf "::warning title=Sanitizer report::%d more parts are in the summary of the job.\n", shown - 8 }
  '
  if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
    {
      echo "### Reports of the sanitizers"
      echo
      echo '```text'
      # A summary holds a megabyte.
      printf '%s\n' "$reports" | head -c 900000
      echo '```'
    } >> "$GITHUB_STEP_SUMMARY"
  fi
fi

errors="$(clean | awk '
  /^(##|::)/ { next }
  # A test that passed may have `error::` in its name.
  /^test .* \.\.\. ok$/ { next }
  /(^|[ :])error( [A-Z]+[0-9]+)?:/ || /^error(\[E[0-9]+\])?[: ]/ || /^(failed|FAILED|FAIL|DIFFERENT|CRASHED)[: ]/ || /^not ok / || /^Unhandled exception/ || /panicked at/ || /^SMOKE .*FAIL/ || /is beyond the memory budget\.$/ || /^The input / || /^Build\.cs .*failed/ {
    if (!seen[$0]++ && ++count <= 40) { print substr($0, 1, 400); place = 3; message = /^failed / ? 5 : 0; report = /^FAIL \(/ }
    next
  }
  # The report of a sample that failed follows it, indented, with the lines that differ.
  report && /^    / { print substr($0, 1, 400); next }
  { report = 0 }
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
