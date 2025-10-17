# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy project files for dependency restoration (layer caching optimization)
COPY ["src/StaxMcp.Api/StaxMcp.Api.csproj", "StaxMcp.Api/"]
COPY ["src/StaxMcp.Core/StaxMcp.Core.csproj", "StaxMcp.Core/"]
COPY ["src/StaxMcp.Infrastructure/StaxMcp.Infrastructure.csproj", "StaxMcp.Infrastructure/"]
COPY ["src/StaxMcp.Tools/StaxMcp.Tools.csproj", "StaxMcp.Tools/"]
COPY ["Directory.Build.props", "./"]

# Restore dependencies (cached layer)
RUN dotnet restore "StaxMcp.Api/StaxMcp.Api.csproj" \
    --runtime linux-x64

# Copy source code
COPY src/ .

# Publish with production optimizations (per ADR-003)
RUN dotnet publish "StaxMcp.Api/StaxMcp.Api.csproj" \
    -c Release \
    -o /app/publish \
    --no-restore \
    --runtime linux-x64 \
    --self-contained false \
    /p:PublishReadyToRun=true \
    /p:PublishTrimmed=true \
    /p:TrimMode=partial \
    /p:DebuggerSupport=false \
    /p:EnableCompressionInSingleFile=true

# Runtime stage - using Chiseled Ubuntu for smaller attack surface
FROM mcr.microsoft.com/dotnet/aspnet:8.0-jammy-chiseled AS runtime
WORKDIR /app

# Create non-root user (more secure than default)
USER $APP_UID

# Copy published application with correct ownership
COPY --from=build --chown=$APP_UID:$APP_UID /app/publish .

# Health check endpoint (ASP.NET Core will respond to SIGTERM for health checks)
# Container orchestrators will use HTTP probes defined in deployment manifests
# No HEALTHCHECK instruction needed - relies on platform-level probes

# Expose port
EXPOSE 8080

# Set optimized environment variables
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 \
    DOTNET_USE_POLLING_FILE_WATCHER=1 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true

# Security labels
LABEL maintainer="Stax MCP Team" \
      version="1.0" \
      description="Stax MCP Server - Production Ready Container" \
      security.non-root="true" \
      security.chiseled="true"

# Entry point with optimized startup
ENTRYPOINT ["dotnet", "StaxMcp.Api.dll"]
