$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot

Write-Host 'Restoring backend dependencies...'
dotnet restore (Join-Path $repositoryRoot 'backend/BuildPro.slnx')
if ($LASTEXITCODE -ne 0) { throw 'Backend dependency restore failed.' }

Write-Host 'Installing web dependencies...'
Push-Location (Join-Path $repositoryRoot 'web')
try {
    if (Test-Path -LiteralPath 'package-lock.json') {
        npm ci
    }
    else {
        npm install
    }
    if ($LASTEXITCODE -ne 0) { throw 'Web dependency installation failed.' }
}
finally {
    Pop-Location
}

Write-Host 'Fetching Flutter dependencies...'
Push-Location (Join-Path $repositoryRoot 'mobile')
try {
    flutter pub get
    if ($LASTEXITCODE -ne 0) { throw 'Flutter dependency restore failed.' }
}
finally {
    Pop-Location
}
