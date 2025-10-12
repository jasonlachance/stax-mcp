# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy project files for dependency restoration
COPY ["src/StaxMcp.Api/StaxMcp.Api.csproj", "StaxMcp.Api/"]
COPY ["src/StaxMcp.Core/StaxMcp.Core.csproj", "StaxMcp.Core/"]
COPY ["src/StaxMcp.Infrastructure/StaxMcp.Infrastructure.csproj", "StaxMcp.Infrastructure/"]
COPY ["src/StaxMcp.Tools/StaxMcp.Tools.csproj", "StaxMcp.Tools/"]
COPY ["Directory.Build.props", "./"]

# Restore dependencies
RUN dotnet restore "StaxMcp.Api/StaxMcp.Api.csproj"

# Copy source code
COPY src/ .

# Publish with ReadyToRun and partial trimming (per ADR-003)
RUN dotnet publish "StaxMcp.Api/StaxMcp.Api.csproj" \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:PublishReadyToRun=true \
    /p:PublishTrimmed=true \
    /p:TrimMode=partial

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

# Install curl for health checks
RUN apt-get update && apt-get install -y curl && rm -rf /var/lib/apt/lists/*

# Copy published application
COPY --from=build /app/publish .

# Create non-root user
RUN groupadd -r appuser && useradd -r -g appuser appuser
RUN chown -R appuser:appuser /app

# Health check endpoint
HEALTHCHECK --interval=30s --timeout=3s --start-period=5s --retries=3 \
  CMD curl -f http://localhost:8080/health || exit 1

# Switch to non-root user
USER appuser

# Expose port
EXPOSE 8080

# Set environment variables
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production

# Entry point
ENTRYPOINT ["dotnet", "StaxMcp.Api.dll"]
