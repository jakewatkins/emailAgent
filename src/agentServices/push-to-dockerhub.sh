#!/bin/bash
set -e

IMAGE_NAME="digital-valet-agentservices"
TAG="${TAG:-latest}"

if [ -z "$DOCKER_HUB_USERNAME" ]; then
    read -rp "Docker Hub username: " DOCKER_HUB_USERNAME
fi

FULL_IMAGE="$DOCKER_HUB_USERNAME/$IMAGE_NAME:$TAG"

echo "Building image..."
docker compose build

echo "Tagging as $FULL_IMAGE..."
docker tag agentservices-digital-valet-services:latest "$FULL_IMAGE"

echo "Pushing to Docker Hub..."
docker push "$FULL_IMAGE"

echo ""
echo "Done. Image pushed to: $FULL_IMAGE"
echo "Copy deploy.sh and docker-compose.deploy.yml to the destination, then run:"
echo "  DOCKER_HUB_USERNAME=$DOCKER_HUB_USERNAME ./deploy.sh"
