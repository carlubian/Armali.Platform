# Blackwing backend image. Build from the Blackwing directory:
#   docker build -f src/backend/Blackwing.Api/Dockerfile .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

# Restore against the central package and build policy files first so the
# restore layer is cached unless a project file or version changes.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/backend/Blackwing.Api/Blackwing.Api.csproj src/backend/Blackwing.Api/
COPY src/backend/Blackwing.Persistence/Blackwing.Persistence.csproj src/backend/Blackwing.Persistence/
RUN dotnet restore src/backend/Blackwing.Api/Blackwing.Api.csproj

COPY src/backend/ src/backend/
RUN dotnet publish src/backend/Blackwing.Api/Blackwing.Api.csproj \
    -c Release \
    --no-restore \
    -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

# curl for the container health check.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

# Dedicated non-root identity. The UID/GID match the documented ownership of the
# host bind mounts for images and Data Protection keys.
RUN groupadd --gid 5526 blackwing \
    && useradd --uid 5526 --gid 5526 --no-create-home --shell /usr/sbin/nologin blackwing \
    && install -d -o 5526 -g 5526 /data/images /data/dataprotection-keys

WORKDIR /app
COPY --from=build /app/publish ./

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

USER 5526:5526

# Liveness only; Compose gates dependents on /health/ready (database + storage).
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 \
    CMD curl -fsS http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "Blackwing.Api.dll"]
