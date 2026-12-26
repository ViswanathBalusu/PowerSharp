#!/usr/bin/env bash
# T36.12.02, FR-TST-461: what the nightly workflow does with the output of `powersharp-flaky quarantine`. One open issue for each flaky test, found by its
# label and its title, and one open pull request that changes tests/quarantine.json. A person merges the request and closes the issues.
#
#   propose-quarantine.sh <folder>    issues.json, issues/, pull-request.md and quarantine.json of the command
#
# Environment: GH_TOKEN and GH_REPO for gh, BASE_BRANCH. The checkout is of BASE_BRANCH. Texts reach gh as arguments and files, never as part of a command.
set -euo pipefail

folder="$1"
branch=quarantine/update
title="E36: Quarantine of flaky tests"

label=$(jq -r '.label' "$folder/issues.json")
if [ "$(jq '.issues | length' "$folder/issues.json")" != "0" ]; then
  gh label create "$label" --color FBCA04 --description "A test that fails now and then (tests/quarantine.json)" --force
  open=$(gh issue list --label "$label" --state open --limit 200 --json number,title)
  jq -c '.issues[]' "$folder/issues.json" | while IFS= read -r issue; do
    name=$(jq -r '.title' <<< "$issue")
    body="$folder/$(jq -r '.bodyFile' <<< "$issue")"
    number=$(jq -r --arg title "$name" 'map(select(.title == $title)) | first | .number // empty' <<< "$open")
    if [ -z "$number" ]; then
      gh issue create --title "$name" --label "$label" --body-file "$body" < /dev/null
    else
      gh issue edit "$number" --body-file "$body" < /dev/null
    fi
  done
fi

request=$(gh pr list --head "$branch" --state open --json number --jq '.[0].number // empty')
if [ ! -s "$folder/pull-request.md" ]; then
  if [ -n "$request" ]; then
    gh pr close "$request" --comment "The rules of spec 36 section 6.8 ask for no change any more."
  fi
  echo "tests/quarantine.json stays as it is."
  exit 0
fi

git switch --quiet -C "$branch"
cp "$folder/quarantine.json" tests/quarantine.json
git -c user.name="github-actions[bot]" -c user.email="41898282+github-actions[bot]@users.noreply.github.com" commit --quiet -m "$title" -- tests/quarantine.json
# Each night builds the branch anew on the base branch; nobody else writes to it.
git push --quiet --force origin "$branch"
if [ -n "$request" ]; then
  gh pr edit "$request" --body-file "$folder/pull-request.md"
else
  gh pr create --head "$branch" --base "$BASE_BRANCH" --title "$title" --body-file "$folder/pull-request.md"
fi
