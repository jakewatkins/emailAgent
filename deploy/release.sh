#!/usr/bin/env bash
# Build, test, containerize and deploy EmailServices.Api and generalHandler to fairladyz.
#   1. Offline tests (Category!=Live) must pass.
#   2. Build the arm64 images, tag them with the git commit and latest, push to Docker Hub.
#   3. Copy deploy/fairladyz/docker-compose.yml to fairladyz, pull and restart the containers.
#   4. Wait for each /health to answer.
# Requires: a clean git tree, `docker login` on this machine, SSH access to fairladyz.
set -euo pipefail

IMAGE=jakewatkins/emailservices-api
HANDLER_IMAGE=jakewatkins/generalhandler
HOST=fairladyz
REMOTE_DIR=apps/emailServices            # relative to the remote home directory
HEALTH_URLS=(http://fairladyz.local:5005/health http://fairladyz.local:3003/health)

# Resolve symlinks: dotnet misbehaves when the repo is reached through the ~/source symlink.
REPO_ROOT="$(cd "$(dirname "$0")/.." && pwd -P)"
cd "$REPO_ROOT"

step() { printf '\n==> %s\n' "$*"; }

if ! git diff --quiet || ! git diff --cached --quiet; then
    echo "Uncommitted changes: commit first so the image tag matches what was built." >&2
    exit 1
fi
TAG="$(git rev-parse --short HEAD)"

step "Offline tests"
dotnet test "$REPO_ROOT/src/emailAgent.sln" --filter "Category!=Live"

step "Build $IMAGE:$TAG"
docker build --platform linux/arm64 \
    -f "$REPO_ROOT/src/EmailServices.Api/Dockerfile" \
    -t "$IMAGE:$TAG" -t "$IMAGE:latest" \
    "$REPO_ROOT/src"

step "Build $HANDLER_IMAGE:$TAG"
# Built from the repo root: generalHandler references src/emailServices (context limited by Dockerfile.dockerignore).
docker build --platform linux/arm64 \
    -f "$REPO_ROOT/handlers/generalHandler/Dockerfile" \
    -t "$HANDLER_IMAGE:$TAG" -t "$HANDLER_IMAGE:latest" \
    "$REPO_ROOT"

step "Push to Docker Hub"
docker push "$IMAGE:$TAG"
docker push "$IMAGE:latest"
docker push "$HANDLER_IMAGE:$TAG"
docker push "$HANDLER_IMAGE:latest"

step "Deploy to $HOST"
ssh "$HOST" "grep -q '^keyvaultName=' $REMOTE_DIR/.env" || {
    echo "$HOST:$REMOTE_DIR/.env has no keyvaultName= line; add it before deploying." >&2
    exit 1
}
ssh "$HOST" "cp $REMOTE_DIR/docker-compose.yml $REMOTE_DIR/docker-compose.yml.bak 2>/dev/null || true"
scp "$REPO_ROOT/deploy/fairladyz/docker-compose.yml" "$HOST:$REMOTE_DIR/docker-compose.yml"
# Over SSH the macOS keychain is unavailable, so Docker Desktop's credential helper fails.
# The images are public, so pull anonymously: use a config with no credsStore, call docker by full
# path and keep /usr/local/bin off PATH (otherwise docker auto-detects docker-credential-osxkeychain).
ssh "$HOST" "cd $REMOTE_DIR && mkdir -p .docker-anon && \
    echo '{\"cliPluginsExtraDirs\":[\"/Applications/Docker.app/Contents/Resources/cli-plugins\"]}' > .docker-anon/config.json && \
    export DOCKER_CONFIG=\$PWD/.docker-anon DOCKER_HOST=unix://\$HOME/.docker/run/docker.sock IMAGE_TAG=$TAG && \
    /usr/local/bin/docker compose pull && \
    /usr/local/bin/docker compose up -d --remove-orphans"

for url in "${HEALTH_URLS[@]}"; do
    step "Health check $url"
    healthy=false
    for _ in $(seq 1 30); do
        if curl -sf "$url" >/dev/null; then
            healthy=true
            break
        fi
        sleep 2
    done
    if [ "$healthy" != true ]; then
        echo "$url did not answer within 60 seconds. Check: ssh $HOST 'cd $REMOTE_DIR && /usr/local/bin/docker compose logs'" >&2
        exit 1
    fi
done
echo "Deployed $IMAGE:$TAG and $HANDLER_IMAGE:$TAG to $HOST and both are healthy."
