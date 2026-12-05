#!/usr/bin/env bash
# Run the live tests (Category=Live) against the real test mailboxes and a running API.
#   ./deploy/live-test.sh                          # API on fairladyz
#   ./deploy/live-test.sh http://localhost:5005    # API in local Docker
# The tests delete and move real mail in jakew@guerillaprogrammer.com and RunsInCirclesScreaming@msn.com.
set -euo pipefail

export EMAIL_API_BASE_URL="${1:-http://fairladyz.local:5005}"

REPO_ROOT="$(cd "$(dirname "$0")/.." && pwd -P)"

curl -sf "$EMAIL_API_BASE_URL/health" >/dev/null || {
    echo "API is not answering at $EMAIL_API_BASE_URL/health" >&2
    exit 1
}

# One project at a time: projects running in parallel race for the same inbox emails.
status=0
for project in emailServices.Tests EmailServices.Api.Tests; do
    printf '\n==> %s (live, API at %s)\n' "$project" "$EMAIL_API_BASE_URL"
    dotnet test "$REPO_ROOT/tests/$project/$project.csproj" --filter "Category=Live" || status=1
done
exit $status
