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

# curl for the container health check; the PostgreSQL 17 client (pg_dump of the
# server's major version) for the backup. gnupg is only needed while adding the
# PostgreSQL apt repository key.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl ca-certificates gnupg \
    && install -d /usr/share/postgresql-common/pgdg \
    && curl -fsSL https://www.postgresql.org/media/keys/ACCC4CF8.asc \
        -o /usr/share/postgresql-common/pgdg/apt.postgresql.org.asc \
    && . /etc/os-release \
    && echo "deb [signed-by=/usr/share/postgresql-common/pgdg/apt.postgresql.org.asc] https://apt.postgresql.org/pub/repos/apt ${VERSION_CODENAME}-pgdg main" \
        > /etc/apt/sources.list.d/pgdg.list \
    && apt-get update \
    && apt-get install -y --no-install-recommends postgresql-client-17 \
    && apt-get purge -y --auto-remove gnupg \
    && rm -rf /var/lib/apt/lists/*

# Dedicated non-root identity. The UID/GID match the documented ownership of the
# host bind mounts for images, backups, and Data Protection keys.
RUN groupadd --gid 5526 blackwing \
    && useradd --uid 5526 --gid 5526 --no-create-home --shell /usr/sbin/nologin blackwing \
    && install -d -o 5526 -g 5526 /data/images /data/backups /data/dataprotection-keys

WORKDIR /app
COPY --from=build /app/publish ./

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

USER 5526:5526

# Liveness only; Compose gates dependents on /health/ready (database + storage).
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 \
    CMD curl -fsS http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "Blackwing.Api.dll"]
