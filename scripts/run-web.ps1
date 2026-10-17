$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$webRoot = Join-Path $repositoryRoot 'web'

if (-not (Test-Path -LiteralPath (Join-Path $webRoot 'node_modules'))) {
    throw 'Web dependencies are missing. Run scripts/setup.ps1 first.'
}

Push-Location $webRoot
try {
    npm run dev
}
finally {
    Pop-Location
}
