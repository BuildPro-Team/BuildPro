$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot

Write-Host 'Restoring backend dependencies...'
dotnet restore (Join-Path $repositoryRoot 'backend/BuildPro.slnx')

Write-Host 'Installing web dependencies...'
Push-Location (Join-Path $repositoryRoot 'web')
try {
    if (Test-Path -LiteralPath 'package-lock.json') {
        npm ci
    }
    else {
        npm install
    }
}
finally {
    Pop-Location
}

Write-Host 'Fetching Flutter dependencies...'
Push-Location (Join-Path $repositoryRoot 'mobile')
try {
    flutter pub get
}
finally {
    Pop-Location
}
