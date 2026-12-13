#!/bin/bash
set -e

# Files needed on destination machine:
#   deploy.sh (this file)
#   docker-compose.deploy.yml
#
# Optional env vars:
#   DOCKER_HUB_USERNAME - Docker Hub username to pull from
#   TAG                 - image tag to pull (default: latest)

IMAGE_NAME="digital-valet-agentservices"
TAG="${TAG:-latest}"

if [ -z "$DOCKER_HUB_USERNAME" ]; then
    read -rp "Docker Hub username: " DOCKER_HUB_USERNAME
fi

FULL_IMAGE="$DOCKER_HUB_USERNAME/$IMAGE_NAME:$TAG"

mkdir -p Data

if [ ! -f .env ]; then
    cat > .env <<EOF
NEW_RELIC_LICENSE_KEY=
NEW_RELIC_ACCOUNT_ID=
EOF
    echo "Created .env — edit it to add credentials if needed."
fi

echo "Pulling $FULL_IMAGE..."
docker pull "$FULL_IMAGE"

echo "Starting services..."
DOCKER_HUB_USERNAME="$DOCKER_HUB_USERNAME" TAG="$TAG" docker compose -f docker-compose.deploy.yml up -d

echo "Waiting for startup..."
sleep 5

if curl -sf http://localhost:8050/api/health > /dev/null; then
    echo "Service is healthy at http://localhost:8050"
else
    echo "Health check failed. Check logs with:"
    echo "  docker compose -f docker-compose.deploy.yml logs"
    exit 1
fi
