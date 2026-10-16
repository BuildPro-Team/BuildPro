$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot

dotnet run `
    --project (Join-Path $repositoryRoot 'backend/src/BuildPro.Api/BuildPro.Api.csproj') `
    --launch-profile http
