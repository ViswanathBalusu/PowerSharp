#!/usr/bin/env bash
# Checks the log of a smoke host and writes its "SMOKE" lines into the summary of the job (FR-PLT-015, FR-PLT-016, T02.05.02 to T02.05.07).
#
#   bash eng/ci/smoke-report.sh <title> <log>
#
# Ends with 0 when a line says "SMOKE DONE PASS" and none says "SMOKE ... FAIL", otherwise with 1 and an annotation that names the first failed
# step. A log that is missing or has no such line is a failure too: the app did not start, or it died. The log of a device may put a time
# and a process before a line and end it with a carriage return, so a line counts from the word SMOKE on.
# Written for bash 3.2, which macOS has.
set -u
if [ $# -ne 2 ]; then
  echo "usage: smoke-report.sh <title> <log>" >&2
  exit 2
fi
title="$1"
log="$2"

lines=""
if [ -f "$log" ]; then
  lines="$(tr -d '\r' < "$log" | sed -n -E 's/^(.*[^A-Za-z0-9_-])?(SMOKE [A-Za-z0-9._-]+ (PASS|FAIL)( .*)?)$/\2/p')"
fi

failure="$(printf '%s\n' "$lines" | grep -m 1 -E '^SMOKE [^ ]+ FAIL' || true)"
if [ -z "$failure" ] && ! printf '%s\n' "$lines" | grep -q -E '^SMOKE DONE PASS$'; then
  failure="The log has no line SMOKE DONE PASS: the app did not start, or it ended early."
fi

{
  echo "### $title"
  echo
  echo '```text'
  if [ -n "$lines" ]; then
    printf '%s\n' "$lines"
  elif [ -f "$log" ]; then
    # Without a step the end of the log is all there is to say why.
    tail -n 30 "$log" | tr -d '\r' | cut -c 1-300
  fi
  if [ -n "$failure" ]; then echo "FAILED: $failure"; fi
  echo '```'
} | tee -a "${GITHUB_STEP_SUMMARY:-/dev/null}"

if [ -n "$failure" ]; then
  message="${failure//'%'/%25}"
  printf '::error title=%s::%s\n' "$title" "$message"
  exit 1
fi
