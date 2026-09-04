#See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

FROM ghcr.io/sterling-retailcore-team/dotnet-base-image:8.0 AS base
WORKDIR /app
# Ports are declared in the final stage — a non-root process cannot bind 80/443.

FROM ghcr.io/sterling-retailcore-team/dotnet-base-image:8.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /app

COPY . .
RUN dotnet restore "./RetailCore-Securities-Management.Api/RetailCore-Securities-Management.Api.csproj"

RUN dotnet build "./RetailCore-Securities-Management.Api/RetailCore-Securities-Management.Api.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release

RUN dotnet publish "./RetailCore-Securities-Management.Api/RetailCore-Securities-Management.Api.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# ── final ─────────────────────────────────────────────────────────────────────
FROM base AS final
WORKDIR /app

COPY --from=publish /app/publish .

# Bind above 1024 so an unprivileged user can listen. Set explicitly rather than
# relying on the base image default, so the two can never drift apart.
# NOTE: the Kubernetes manifest MUST match — containerPort 8080 and targetPort 8080
# in the GitOps values.yaml — or the pod starts but the Service sends traffic nowhere.
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

# Create the non-root user and hand it ownership of the app directory — including
# /app/logs, the Serilog File-sink target: this service writes logs/log.txt at
# runtime (appsettings Serilog:WriteTo:File), and a root-owned /app would fail it
# with "Permission denied". Both the user creation and chown must happen BEFORE
# USER — after it, the build has no privilege to chown.
RUN useradd --uid 10001 --create-home --shell /usr/sbin/nologin appuser \
    && mkdir -p /app/logs \
    && chown -R appuser:appuser /app

# Numeric UID, not the name: Kubernetes runAsNonRoot verifies the UID without a
# passwd lookup, and a name-only USER can still be rejected as "might be root".
USER 10001

ENTRYPOINT ["dotnet", "RetailCore-Securities-Management.Api.dll"]
