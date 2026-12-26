#!/usr/bin/env bash
# One issue for each job of a scheduled workflow that fails (FR-PLT-055, T02.05.08).
#
#   bash eng/ci/report-failures.sh <workflow file>
#
# A job is a key below `jobs:`; the legs of a matrix share one issue. For a job that failed, the open issue "[<workflow>] <job> failing" with the label
# ci-failure gets a comment, or it is opened: the run, the legs that failed and the first error that a leg showed as an annotation. For a job that
# passed, the open issue is closed. A job that was skipped changes nothing. A job that ran out of time counts as failed; GitHub calls it cancelled.
#
# Environment: NEEDS is the `needs` context of the calling job as JSON (results by job), GH_TOKEN may read the run and its checks and write issues, and the
# variables that GitHub sets in every step (GITHUB_REPOSITORY, GITHUB_WORKFLOW, GITHUB_RUN_ID, GITHUB_RUN_ATTEMPT, GITHUB_SERVER_URL).
# The text of an annotation is data: it reaches gh in a file, inside a code block, so that it is no markup and mentions nobody.
set -euo pipefail
if [ $# -ne 1 ]; then
  echo "usage: report-failures.sh <workflow file>" >&2
  exit 2
fi
workflow_file="$1"
label="ci-failure"
run_url="$GITHUB_SERVER_URL/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID"
work="$(mktemp -d "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/failures.XXXXXX")"
trap 'rm -rf "$work"' EXIT

jq -r 'to_entries[] | [.key, .value.result] | @tsv' <<< "$NEEDS" > "$work/results.tsv"

# The API names a leg by the `name:` of its job with the values of the matrix in it, and does not say the key. This is key and name of each job.
awk '
  /^[^ #]/ { jobs = ($0 ~ /^jobs:/) }
  jobs && /^  [A-Za-z0-9_-]+:/ { key = $1; sub(/:.*/, "", key); print key "\t" key; next }
  jobs && /^    name: / { name = $0; sub(/^    name: +/, "", name); gsub(/^"|"$/, "", name); print key "\t" name }
' "$workflow_file" | jq -R -s 'split("\n") | map(select(. != "") | split("\t") | {key: .[0], name: .[1]}) | group_by(.key) | map(.[-1])' > "$work/names.json"

# The legs that did not pass, each with its job: of the names that fit, the one with the most fixed text ("fuzz (a)" before "fuzz (${{ matrix.target }})").
# A leg of a called workflow is "<name> / <leg>". Without this list the issues still have the run.
gh api --paginate "repos/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID/attempts/${GITHUB_RUN_ATTEMPT:-1}/jobs?per_page=100" \
  --jq '.jobs[] | select(.conclusion == "failure" or .conclusion == "timed_out" or .conclusion == "cancelled")
        | {id, name, conclusion, url: .html_url, step: ([.steps[]? | select(.conclusion == "failure" or .conclusion == "cancelled") | .name][0] // "")}' \
  > "$work/legs.jsonl" || echo "::warning::The jobs of the run could not be read; the issues have the run only."
jq -s --slurpfile names "$work/names.json" '
  def pattern: [splits("\\$\\{\\{[^}]*\\}\\}")] | map(gsub("(?<c>[^A-Za-z0-9 ])"; "\\\(.c)")) | "^" + join(".*") + "( \\(.*\\))?( / .*)?$";
  def fixed: gsub("\\$\\{\\{[^}]*\\}\\}"; "") | length;
  map(. as $leg | . + {job: ([$names[0][] | select(.name as $n | $leg.name | test($n | pattern))] | max_by(.name | fixed) | .key)})
' "$work/legs.jsonl" > "$work/legs.json"

gh issue list --repo "$GITHUB_REPOSITORY" --label "$label" --state open --limit 200 --json number,title > "$work/open.json"

# The first error that says more than that a step failed.
first_error() {
  gh api "repos/$GITHUB_REPOSITORY/check-runs/$1/annotations?per_page=50" \
    --jq '[.[] | select(.annotation_level == "failure") | .message | select(startswith("Process completed with exit code") | not)][0] // ""' || true
}

labelled=0
while IFS=$'\t' read -r job result <&3; do
  title="[$GITHUB_WORKFLOW] $job failing"
  number="$(jq -r --arg title "$title" '[.[] | select(.title == $title) | .number] | min // empty' "$work/open.json")"
  case "$result" in
    success)
      if [ -n "$number" ]; then
        echo "$job passes again: closing #$number."
        gh issue close "$number" --repo "$GITHUB_REPOSITORY" --comment "The job \`$job\` passes again: $run_url"
      fi
      ;;
    failure | cancelled)
      {
        echo "The job \`$job\` of the workflow \`$GITHUB_WORKFLOW\` failed: $run_url"
        echo
        jq -r --arg job "$job" '
          def plain: gsub("[^A-Za-z0-9 ,.:/()_+-]"; "");
          .[] | select(.job == $job)
          | "- [\(.name | plain)](\(.url)): " + (if .conclusion == "failure" then "failed" else "stopped, or out of time" end) + (if .step == "" then "" else " in \"\(.step | plain)\"" end)' "$work/legs.json"
        error=""
        for id in $(jq -r --arg job "$job" '[.[] | select(.job == $job and .conclusion == "failure") | .id][:5][]' "$work/legs.json"); do
          error="$(first_error "$id")"
          if [ -n "$error" ]; then break; fi
        done
        if [ -n "$error" ]; then
          echo
          echo "First failure:"
          echo
          echo '````text'
          printf '%s\n' "$error" | tr -d '\r' | sed 's/````*/```/g' | head -n 40 | cut -c 1-400
          echo '````'
        fi
        echo
        echo "The issue is closed when the job passes in a later scheduled run (docs/dev/ci.md)."
      } > "$work/body.md"
      if [ -n "$number" ]; then
        echo "$job still fails: comment on #$number."
        gh issue comment "$number" --repo "$GITHUB_REPOSITORY" --body-file "$work/body.md"
      else
        echo "$job failed: opening an issue."
        if [ "$labelled" -eq 0 ]; then
          gh label create "$label" --repo "$GITHUB_REPOSITORY" --color B60205 --description "A scheduled job fails; closed when it passes again" --force
          labelled=1
        fi
        gh issue create --repo "$GITHUB_REPOSITORY" --title "$title" --label "$label" --body-file "$work/body.md"
      fi
      ;;
    *) echo "$job: $result, nothing to do." ;;
  esac
done 3< "$work/results.tsv"
