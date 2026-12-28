FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/AgentServices/AgentServices.csproj ./AgentServices/
RUN dotnet restore ./AgentServices/AgentServices.csproj
COPY src/AgentServices/ ./AgentServices/
RUN dotnet publish ./AgentServices/AgentServices.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
RUN apt-get update && apt-get install -y curl && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish .
EXPOSE 8050
ENV ASPNETCORE_URLS=http://+:8050
HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
    CMD curl -f http://localhost:8050/api/health || exit 1
ENTRYPOINT ["dotnet", "AgentServices.dll"]
