# API image. Multi-stage: the SDK builds, only the runtime ships.

# ---------- Build ----------
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Project files first, so the restore layer is cached until a dependency actually changes.
COPY Directory.Build.props ./
COPY src/AIDataAnalyst.Domain/AIDataAnalyst.Domain.csproj src/AIDataAnalyst.Domain/
COPY src/AIDataAnalyst.Application/AIDataAnalyst.Application.csproj src/AIDataAnalyst.Application/
COPY src/AIDataAnalyst.Infrastructure/AIDataAnalyst.Infrastructure.csproj src/AIDataAnalyst.Infrastructure/
COPY src/AIDataAnalyst.API/AIDataAnalyst.API.csproj src/AIDataAnalyst.API/
RUN dotnet restore src/AIDataAnalyst.API/AIDataAnalyst.API.csproj

COPY src/ src/
RUN dotnet publish src/AIDataAnalyst.API/AIDataAnalyst.API.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

# ---------- Runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime

# QuestPDF renders text through its native engine and needs fontconfig plus at least one font on
# the system; the base image ships neither.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libfontconfig1 fonts-dejavu-core \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app

# Uploads, sandboxes and reports live on a volume; the app user must own it.
RUN mkdir -p /app/storage /app/logs && chown -R app:app /app

COPY --from=build --chown=app:app /app/publish .

# The non-root user that ships with the .NET 8+ images.
USER app

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_RUNNING_IN_CONTAINER=true \
    FileUpload__StorageRootPath=/app/storage

EXPOSE 8080

ENTRYPOINT ["dotnet", "AIDataAnalyst.API.dll"]
