$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repositoryRoot 'backend/BuildPro.slnx'

Write-Host 'Restoring and building backend...'
dotnet restore $solution
if ($LASTEXITCODE -ne 0) { throw 'Backend dependency restore failed.' }
dotnet build $solution --configuration Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Backend build failed.' }
dotnet test $solution --configuration Release --no-build
if ($LASTEXITCODE -ne 0) { throw 'Backend tests failed.' }

Write-Host 'Checking web application...'
Push-Location (Join-Path $repositoryRoot 'web')
try {
    npm ci
    if ($LASTEXITCODE -ne 0) { throw 'Web dependency installation failed.' }
    npm run check
    if ($LASTEXITCODE -ne 0) { throw 'Web checks failed.' }
}
finally {
    Pop-Location
}

Write-Host 'Checking Flutter application...'
Push-Location (Join-Path $repositoryRoot 'mobile')
try {
    flutter pub get
    if ($LASTEXITCODE -ne 0) { throw 'Flutter dependency restore failed.' }
    flutter analyze
    if ($LASTEXITCODE -ne 0) { throw 'Flutter analysis failed.' }
    flutter test
    if ($LASTEXITCODE -ne 0) { throw 'Flutter tests failed.' }
}
finally {
    Pop-Location
}
