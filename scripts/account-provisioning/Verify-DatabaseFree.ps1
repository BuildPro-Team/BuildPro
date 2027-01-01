[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$verificationRoot = 'D:\DeveloperData\AI\Temp\real-account-provisioning'
$directory = Get-Item -LiteralPath $verificationRoot
while ($null -ne $directory) {
    if ($directory -isnot [IO.DirectoryInfo] -or $directory.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        throw 'The verification root and its parents must be real directories on D:.'
    }
    $directory = $directory.Parent
}

$runRoot = Join-Path $verificationRoot ('verification-' + [Guid]::NewGuid().ToString('N'))
$cache = Join-Path $verificationRoot 'nuget\packages'
$cacheAncestors = Get-Item -LiteralPath $cache
while ($cacheAncestors.FullName -ne $verificationRoot) {
    if ($cacheAncestors -isnot [IO.DirectoryInfo] -or $cacheAncestors.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        throw 'The existing offline NuGet cache must use real directories under the verified root.'
    }
    $cacheAncestors = $cacheAncestors.Parent
}

New-Item -ItemType Directory -Path $runRoot | Out-Null
$paths = @{
    TEMP = 'tmp'
    TMP = 'tmp'
    TMPDIR = 'tmp'
    APPDATA = 'appdata'
    LOCALAPPDATA = 'localappdata'
    DOTNET_CLI_HOME = 'dotnet-home'
    NUGET_PACKAGES = 'nuget\packages'
    NUGET_HTTP_CACHE_PATH = 'nuget\http-cache'
    NUGET_PLUGINS_CACHE_PATH = 'nuget\plugins-cache'
    NUGET_SCRATCH = 'nuget\scratch'
    MSBUILDDEBUGPATH = 'msbuild-debug'
}
foreach ($entry in $paths.GetEnumerator()) {
    $destination = Join-Path $runRoot $entry.Value
    [IO.Directory]::CreateDirectory($destination) | Out-Null
    [Environment]::SetEnvironmentVariable($entry.Key, $destination, 'Process')
}

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = '1'
$env:MSBUILDDISABLENODEREUSE = '1'
foreach ($variable in 'BUILDPRO_PROVISIONING_TEST_CONNECTION_STRING','BUILDPRO_DISPOSABLE_POSTGRES_PROOF',
    'BUILDPRO_PROVISIONING_TEST_NEIGHBOR_OID','BUILDPRO_MIGRATIONS_CONNECTION_STRING',
    'BUILDPRO_TEST_CONNECTION_STRING','NUGET_PLUGIN_PATHS',
    'NUGET_NETFX_PLUGIN_PATHS','NUGET_NETCORE_PLUGIN_PATHS') {
    [Environment]::SetEnvironmentVariable($variable, $null, 'Process')
}

$config = Join-Path $runRoot 'NuGet.Config'
@'
<configuration>
  <packageSources><clear /></packageSources>
  <fallbackPackageFolders><clear /></fallbackPackageFolders>
</configuration>
'@ | Set-Content -LiteralPath $config -Encoding UTF8

$project = Join-Path $PSScriptRoot 'tests\BuildPro.AccountProvisioning.Tests.csproj'
$artifacts = Join-Path $runRoot 'artifacts'
$results = Join-Path $runRoot 'test-results'
Write-Output "Verification output is under $runRoot"

Push-Location (Join-Path $PSScriptRoot '..\..')
try {
    dotnet restore $project --artifacts-path $artifacts --configfile $config --source $cache -p:NuGetAudit=false
    if ($LASTEXITCODE -ne 0) { throw 'Offline restore failed.' }

    dotnet build $project --artifacts-path $artifacts --no-restore -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

    dotnet test $project --artifacts-path $artifacts --no-build --no-restore --results-directory $results `
        --filter 'FullyQualifiedName!~BuildPro.AccountProvisioning.Tests.Integration.' `
        --logger 'trx;LogFileName=account-provisioning-unit.trx'
    if ($LASTEXITCODE -ne 0) { throw 'Database-free tests failed.' }
}
finally {
    Pop-Location
}
