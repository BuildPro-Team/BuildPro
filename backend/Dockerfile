FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json ./
COPY backend/src/ backend/src/
COPY scripts/docker-tools/ scripts/docker-tools/
COPY scripts/project-mobile-fixture/FixtureEnvelope.cs scripts/project-mobile-fixture/
RUN dotnet publish backend/src/BuildPro.Api/BuildPro.Api.csproj -c Release -o /out/api /p:UseAppHost=false \
    && dotnet publish scripts/docker-tools/BuildPro.ContainerTools.csproj -c Release -o /out/tools /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
USER root
RUN apt-get update && apt-get install -y --no-install-recommends curl \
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

# Temporary integration CI only; never shipped in the API image.
FROM build AS integration-tests
COPY backend/BuildPro.slnx backend/
COPY backend/tests/ backend/tests/
COPY .config/dotnet-tools.json .config/
RUN dotnet restore backend/BuildPro.slnx \
    && dotnet build backend/BuildPro.slnx -c Release --no-restore \
    && dotnet tool restore
ENTRYPOINT ["sh", "-c", "export BUILDPRO_TEST_CONNECTION_STRING=\"$(cat /run/secrets/test_connection)\"; export BUILDPRO_MIGRATIONS_CONNECTION_STRING=\"$BUILDPRO_TEST_CONNECTION_STRING\"; dotnet test backend/BuildPro.slnx -c Release --no-build --logger 'console;verbosity=quiet' && dotnet ef migrations has-pending-model-changes --project backend/src/BuildPro.Infrastructure --startup-project backend/src/BuildPro.Api --configuration Release --no-build"]
