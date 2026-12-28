#!/usr/bin/env bash
# Build, test, containerize and deploy agentServices, EmailServices.Api and generalHandler to fairladyz.
# Run by release.sh in the repo root; can also be run alone.
#   1. Offline tests (Category!=Live) must pass.
#   2. Build the arm64 images, tag them with the git commit and latest, push to Docker Hub.
#   3. Copy the compose files to fairladyz, pull and restart the containers. agentServices' Data folder is left alone.
#   4. Wait for each /health to answer.
# Requires: a clean git tree, `docker login` on this machine, SSH access to fairladyz.
set -euo pipefail

IMAGE=jakewatkins/emailservices-api
HANDLER_IMAGE=jakewatkins/generalhandler
DOCKER_HUB_USERNAME=jakewatkins
AGENT_SERVICES_IMAGE=$DOCKER_HUB_USERNAME/digital-valet-agentservices
HOST=fairladyz
REMOTE_DIR=apps/emailServices            # relative to the remote home directory
AGENT_SERVICES_DIR=apps/agentServices
HEALTH_URLS=(http://fairladyz.local:8050/api/health http://fairladyz.local:5005/health http://fairladyz.local:3003/health)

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
dotnet test "$REPO_ROOT/src/agentServices/src/AgentServices.Tests/AgentServices.Tests.csproj"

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

step "Build $AGENT_SERVICES_IMAGE:$TAG"
docker build --platform linux/arm64 \
    -t "$AGENT_SERVICES_IMAGE:$TAG" -t "$AGENT_SERVICES_IMAGE:latest" \
    "$REPO_ROOT/src/agentServices"

step "Push to Docker Hub"
docker push "$IMAGE:$TAG"
docker push "$IMAGE:latest"
docker push "$HANDLER_IMAGE:$TAG"
docker push "$HANDLER_IMAGE:latest"
docker push "$AGENT_SERVICES_IMAGE:$TAG"
docker push "$AGENT_SERVICES_IMAGE:latest"

step "Deploy to $HOST"
ssh "$HOST" "grep -q '^keyvaultName=' $REMOTE_DIR/.env" || {
    echo "$HOST:$REMOTE_DIR/.env has no keyvaultName= line; add it before deploying." >&2
    exit 1
}
# deploy_compose <local compose file> <remote dir>
# Over SSH the macOS keychain is unavailable, so Docker Desktop's credential helper fails.
# The images are public, so pull anonymously: use a config with no credsStore, call docker by full
# path and keep /usr/local/bin off PATH (otherwise docker auto-detects docker-credential-osxkeychain).
deploy_compose() {
    local file
    file="$(basename "$1")"
    ssh "$HOST" "cp $2/$file $2/$file.bak 2>/dev/null || true"
    scp "$1" "$HOST:$2/$file"
    ssh "$HOST" "cd $2 && mkdir -p .docker-anon && \
        echo '{\"cliPluginsExtraDirs\":[\"/Applications/Docker.app/Contents/Resources/cli-plugins\"]}' > .docker-anon/config.json && \
        export DOCKER_CONFIG=\$PWD/.docker-anon DOCKER_HOST=unix://\$HOME/.docker/run/docker.sock \
            IMAGE_TAG=$TAG TAG=$TAG DOCKER_HUB_USERNAME=$DOCKER_HUB_USERNAME && \
        /usr/local/bin/docker compose -f $file pull && \
        /usr/local/bin/docker compose -f $file up -d --remove-orphans"
}
deploy_compose "$REPO_ROOT/src/agentServices/docker-compose.deploy.yml" "$AGENT_SERVICES_DIR"
deploy_compose "$REPO_ROOT/deploy/fairladyz/docker-compose.yml" "$REMOTE_DIR"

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
        echo "$url did not answer within 60 seconds. Check the container logs on $HOST with '/usr/local/bin/docker logs'" >&2
        exit 1
    fi
done
echo "Deployed $AGENT_SERVICES_IMAGE:$TAG, $IMAGE:$TAG and $HANDLER_IMAGE:$TAG to $HOST and all are healthy."
