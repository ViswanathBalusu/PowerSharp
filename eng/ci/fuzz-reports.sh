#!/usr/bin/env bash
# Opens a report for each finding of a fuzz campaign that has none yet (FR-TST-241, FR-TST-503, T36.23.02, T26.14.03).
#
#   bash eng/ci/fuzz-reports.sh list | plan | open
#
# A workflow runs the three as steps of their own, so that a token and a finding are never in the same one:
#
#   list  asks the trackers for the open reports. It has the tokens and reads no finding.
#   plan  runs `PowerSharp.Fuzz report-findings` (built before, Release), which reads the store. It needs no token. It writes one file for each
#         new report: a finding that can be a vulnerability becomes a draft security advisory, the others public issues.
#   open  hands these files to `gh`. No input and no message of a failure is in them.
#
# FUZZ_DIR is the folder of the campaign, outside of the workspace; the finding store is $FUZZ_DIR/store. GH_TOKEN may write issues, and
# ADVISORY_TOKEN (the secret FUZZ_SECURITY_TOKEN) may write draft security advisories.
set -euo pipefail

: "${FUZZ_DIR:?the folder of the campaign}"

# Ends the step when the campaign found nothing.
needs_findings() {
  if [ ! -d "$FUZZ_DIR/store" ] || [ -z "$(ls -A "$FUZZ_DIR/store")" ]; then
    echo "No findings to report."
    exit 0
  fi
}

case "${1:-}" in
  list)
    needs_findings
    mkdir -p "$FUZZ_DIR/known"
    gh issue list --repo "$GITHUB_REPOSITORY" --state open --search '"[fuzz]" in:title' --limit 1000 --json title > "$FUZZ_DIR/known/public.json"
    if [ -n "${ADVISORY_TOKEN:-}" ]; then
      GH_TOKEN="$ADVISORY_TOKEN" gh api --paginate "repos/$GITHUB_REPOSITORY/security-advisories?per_page=100" > "$FUZZ_DIR/known/security.json"
    else
      echo "[]" > "$FUZZ_DIR/known/security.json"
    fi
    ;;
  plan)
    needs_findings
    args=(report-findings --findings "$FUZZ_DIR/store" --out "$FUZZ_DIR/issues"
          --run-url "$GITHUB_SERVER_URL/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID")
    for group in public security; do
      if [ -f "$FUZZ_DIR/known/$group.json" ]; then args+=("--known-$group" "$FUZZ_DIR/known/$group.json"); fi
    done
    dotnet fuzz/PowerSharp.Fuzz/bin/Release/net10.0/PowerSharp.Fuzz.dll "${args[@]}"
    ;;
  open)
    plan="$FUZZ_DIR/issues/plan.tsv"
    if [ ! -s "$plan" ]; then
      echo "No reports to open."
      exit 0
    fi
    failed=0
    while IFS=$'\t' read -r route file title; do
      case "$route" in
        public)
          gh issue create --repo "$GITHUB_REPOSITORY" --title "$title" --body-file "$FUZZ_DIR/issues/$file" < /dev/null || failed=1
          ;;
        security)
          if [ -z "${ADVISORY_TOKEN:-}" ]; then
            echo "::error::The secret FUZZ_SECURITY_TOKEN is not set: a security-relevant finding was not reported."
            failed=1
          else
            GH_TOKEN="$ADVISORY_TOKEN" gh api --method POST "repos/$GITHUB_REPOSITORY/security-advisories" --input "$FUZZ_DIR/issues/$file" --silent < /dev/null || failed=1
          fi
          ;;
        *)
          echo "::error::The plan names the unknown route '$route'."
          failed=1
          ;;
      esac
    done < "$plan"
    exit "$failed"
    ;;
  *)
    echo "usage: fuzz-reports.sh list | plan | open" >&2
    exit 2
    ;;
esac
