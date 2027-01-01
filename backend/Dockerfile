FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json ./
COPY backend/src/ backend/src/
COPY scripts/docker-tools/ scripts/docker-tools/
RUN dotnet publish backend/src/BuildPro.Api/BuildPro.Api.csproj -c Release -o /out/api /p:UseAppHost=false \
    && dotnet publish scripts/docker-tools/BuildPro.ContainerTools.csproj -c Release -o /out/tools /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
USER root
# Apply available operating-system security fixes before installing runtime tooling.
RUN apt-get update && apt-get upgrade -y --no-install-recommends \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /var/lib/buildpro/keys \
    && chown "$APP_UID:$APP_UID" /var/lib/buildpro/keys \
    && chmod 700 /var/lib/buildpro/keys
USER $APP_UID

FROM runtime AS tools
COPY --from=build /out/tools/ ./
ENTRYPOINT ["dotnet", "BuildPro.ContainerTools.dll"]

FROM runtime AS api
COPY --from=build /out/api/ ./
EXPOSE 8443
ENTRYPOINT ["dotnet", "BuildPro.Api.dll"]
