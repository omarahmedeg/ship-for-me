# One Dockerfile for every .NET service. Build context is the repository root:
#   docker build -f src/Dockerfile \
#     --build-arg PROJECT=src/Services/Orders/ShipForMe.Orders.csproj \
#     --build-arg ASSEMBLY=ShipForMe.Orders -t shipforme/orders .

# The SDK stage always runs on the build machine's own architecture: `dotnet publish` output is portable (no apphost, native
# libraries for every platform ship under runtimes/), so multi-arch images (amd64 + arm64) build fast without emulating the compiler.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
ARG PROJECT
ARG BUILD_CONFIGURATION=Release

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src ./src
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet restore "$PROJECT" && \
    dotnet publish "$PROJECT" -c "$BUILD_CONFIGURATION" -o /out --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# curl is only used by container health checks.
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*

COPY --from=build /out .

ARG ASSEMBLY
ENV ASSEMBLY=${ASSEMBLY} \
    Urls=http://+:8080 \
    DOTNET_EnableDiagnostics=0 \
    DOTNET_TieredPGO=1

# The base image ships an unprivileged "app" user; never run as root.
USER $APP_UID
EXPOSE 8080

HEALTHCHECK --interval=15s --timeout=3s --start-period=40s --retries=5 \
  CMD curl -fsS http://localhost:8080/health/live || exit 1

# Extra arguments pass through, e.g. "--migrate" runs database migrations and exits.
ENTRYPOINT ["sh", "-c", "exec dotnet \"${ASSEMBLY}.dll\" \"$@\"", "--"]
