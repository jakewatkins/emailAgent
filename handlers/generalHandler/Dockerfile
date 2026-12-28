# generalHandler Dockerfile
# Build from the repository root (generalHandler references src/emailServices):
#   docker build -f handlers/generalHandler/Dockerfile -t jakewatkins/generalhandler .
# Dockerfile.dockerignore (next to this file) limits the build context to the two projects it needs.

# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy project files and restore
COPY ["handlers/generalHandler/generalHandler.csproj", "handlers/generalHandler/"]
COPY ["src/emailServices/emailServices.csproj", "src/emailServices/"]
RUN dotnet restore "handlers/generalHandler/generalHandler.csproj"

# Copy source and publish
COPY handlers/generalHandler/ handlers/generalHandler/
COPY src/emailServices/ src/emailServices/
RUN dotnet publish "handlers/generalHandler/generalHandler.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Non-root user and log directory (the .NET 10 images are Ubuntu-based)
RUN groupadd --system --gid 1001 handler && \
    useradd --system --uid 1001 --gid handler --no-create-home handler && \
    apt-get update && apt-get install -y --no-install-recommends curl && \
    rm -rf /var/lib/apt/lists/* && \
    mkdir /logs

COPY --from=build /app/publish .

RUN chown -R handler:handler /app /logs
USER handler

ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_HTTP_PORTS=8080
# Keep logs on the mounted /logs volume
ENV Serilog__WriteTo__File__Args__path=/logs/generalHandler-.log

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=3s --start-period=5s --retries=3 \
    CMD curl -f http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "generalHandler.dll"]
