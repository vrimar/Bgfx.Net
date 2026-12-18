#!/usr/bin/env bash
set -euo pipefail

if [ "$#" -ne 1 ]; then
    echo "Usage: $0 <rid>" >&2
    exit 1
fi

RID="$1"
name="$(bash "$(dirname "$0")/native-fingerprint.sh" "$RID")"
# Fork PR runs upload artifacts into this repository too; only its own runs are trusted.
run="$(gh api "repos/$GITHUB_REPOSITORY/actions/artifacts?name=$name&per_page=100" --jq '
    [.artifacts[] | select(.expired | not) | select(.workflow_run.head_repository_id == .workflow_run.repository_id)]
    | first | .workflow_run.id // empty')"

echo "name=$name" >> "$GITHUB_OUTPUT"
echo "run-id=$run" >> "$GITHUB_OUTPUT"
if [ -n "$run" ]; then
    echo "::notice::$RID reuses $name from run $run"
fi
