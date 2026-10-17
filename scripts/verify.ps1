$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repositoryRoot 'backend/BuildPro.slnx'

Write-Host 'Restoring and building backend...'
dotnet restore $solution
dotnet build $solution --configuration Release --no-restore
dotnet test $solution --configuration Release --no-build

Write-Host 'Checking web application...'
Push-Location (Join-Path $repositoryRoot 'web')
try {
    npm ci
    npm run lint
    npm test
    npm run build
}
finally {
    Pop-Location
}

Write-Host 'Checking Flutter application...'
Push-Location (Join-Path $repositoryRoot 'mobile')
try {
    flutter pub get
    flutter analyze
    flutter test
}
finally {
    Pop-Location
}
