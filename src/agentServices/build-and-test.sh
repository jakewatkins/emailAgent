#!/bin/bash
set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

echo "Building..."
dotnet build "$SCRIPT_DIR/src/AgentServices/AgentServices.csproj" && \
dotnet build "$SCRIPT_DIR/src/AgentServices.Tests/AgentServices.Tests.csproj"

echo "Running tests..."
dotnet test "$SCRIPT_DIR/src/AgentServices.Tests/AgentServices.Tests.csproj" --no-build
