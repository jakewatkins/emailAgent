#!/usr/bin/env bash
# Build, test and deploy the whole email agent solution with one command.
#   1. Publish emailAgent and mailRouter to artifacts/publish, so a build failure stops everything before any deploy.
#   2. deploy/release.sh: run the offline tests, then deploy agentServices, EmailServices.Api and generalHandler to fairladyz.
#   3. Install emailAgent and mailRouter in ~/apps on this Mac.
# Requires: a clean git tree, Docker running with `docker login` done, SSH access to fairladyz.
set -euo pipefail

APPS_DIR="$HOME/apps"

# Resolve symlinks: dotnet misbehaves when the repo is reached through the ~/source symlink.
REPO_ROOT="$(cd "$(dirname "$0")" && pwd -P)"
PUBLISH_DIR="$REPO_ROOT/artifacts/publish"

step() { printf '\n==> %s\n' "$*"; }

# publish <app> <project file> <settings file>
publish() {
    step "Publish $1"
    rm -rf "${PUBLISH_DIR:?}/$1"
    dotnet publish "$2" -c Release -r osx-arm64 --self-contained false -o "$PUBLISH_DIR/$1"
    # emailAgent's settings.json isn't in git, so a fresh clone builds without it
    [ -f "$PUBLISH_DIR/$1/$3" ] || { echo "$1 was published without $3; add it to the project first." >&2; exit 1; }
}

# install_app <app>: mirror the published files, keeping the tokens and logs the app created
install_app() {
    step "Install $APPS_DIR/$1"
    mkdir -p "$APPS_DIR/$1"
    rsync -a --delete --exclude '/*_tokens/' --exclude '/logs/' --exclude '/*.log' \
        "$PUBLISH_DIR/$1/" "$APPS_DIR/$1/"
}

if ! git -C "$REPO_ROOT" diff --quiet HEAD; then
    echo "Uncommitted changes: commit first so what is deployed matches a commit." >&2
    exit 1
fi

publish emailAgent "$REPO_ROOT/src/emailAgent/EmailAgent.csproj" settings.json
publish mailRouter "$REPO_ROOT/src/mailRouter/mailRouter.csproj" appsettings.json

"$REPO_ROOT/deploy/release.sh"

install_app emailAgent
install_app mailRouter

step "Released $(git -C "$REPO_ROOT" rev-parse --short HEAD)"
