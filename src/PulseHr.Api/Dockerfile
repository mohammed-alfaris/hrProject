# syntax=docker/dockerfile:1.6
#
# Multi-stage build for the PulseHr .NET 9 API.
# Build context expected to be the repo root (so Docker can copy the whole solution + sibling projects).
#
# Build:    docker build -f src/PulseHr.Api/Dockerfile -t pulsehr-api:dev .
# Run:      docker run --rm -p 5097:8080 \
#             -e "ConnectionStrings__DefaultConnection=Server=host.docker.internal,1433;..." \
#             -e "Jwt__Key=<long random>" \
#             pulsehr-api:dev

# ─── Build stage ─────────────────────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Copy csproj files first for better layer-cache reuse: only re-restores when one of these changes.
COPY PulseHr.sln .
COPY src/PulseHr.Domain/PulseHr.Domain.csproj                  src/PulseHr.Domain/
COPY src/PulseHr.Application/PulseHr.Application.csproj        src/PulseHr.Application/
COPY src/PulseHr.Infrastructure/PulseHr.Infrastructure.csproj  src/PulseHr.Infrastructure/
COPY src/PulseHr.Api/PulseHr.Api.csproj                        src/PulseHr.Api/

RUN dotnet restore src/PulseHr.Api/PulseHr.Api.csproj

# Copy the rest of the source and publish.
COPY src/ src/
RUN dotnet publish src/PulseHr.Api/PulseHr.Api.csproj \
      -c Release \
      -o /app/publish \
      --no-restore \
      /p:UseAppHost=false

# ─── Runtime stage ───────────────────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app

# Run as a non-root user for least privilege. The aspnet image ships an `app` user (uid 1654).
USER app

ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_URLS=http://+:8080
ENV DOTNET_RUNNING_IN_CONTAINER=true

# Listen on 8080 — non-privileged, matches docker-compose port mapping.
EXPOSE 8080

# Optional culture support (for the Arabic resx) — invariant globalization is OFF by default in
# the aspnet base image, which is what we want.

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "PulseHr.Api.dll"]
