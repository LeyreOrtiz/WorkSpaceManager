# Imagen de SpaceManagementService (WorkSpaceManager)
# Build desde WorkSpaceManager_FullStack/src para poder copiar Shared/:
#   docker build -f Services/SpaceManagementService/Dockerfile -t wsm-space WorkSpaceManager_FullStack/src

# --- Etapa 1: compilar y publicar con el SDK -------------------------------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

# Primero solo los .csproj: la capa de restore se reutiliza mientras no
# cambien las dependencias (build más rápido en el pipeline)
COPY Shared/Common/Common.csproj Shared/Common/
COPY Shared/DTOs/DTOs.csproj     Shared/DTOs/
COPY Shared/Models/Models.csproj Shared/Models/
COPY Services/SpaceManagementService/SpaceManagementService.csproj Services/SpaceManagementService/
RUN dotnet restore Services/SpaceManagementService/SpaceManagementService.csproj

COPY Shared/ Shared/
COPY Services/SpaceManagementService/ Services/SpaceManagementService/
RUN dotnet publish Services/SpaceManagementService/SpaceManagementService.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# --- Etapa 2: imagen final, solo runtime y sin root -------------------------
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
ARG VERSION=dev
ARG REVISION=unknown
LABEL org.opencontainers.image.title="wsm-space" \
      org.opencontainers.image.source="https://github.com/LeyreOrtiz/WorkSpaceManager" \
      org.opencontainers.image.version="${VERSION}" \
      org.opencontainers.image.revision="${REVISION}"
ENV URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_RUNNING_IN_CONTAINER=true
EXPOSE 8080
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "WorkSpaceManager.SpaceManagementService.dll"]
