$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot

function Invoke-NativeStep {
    param (
        [string]$Phase,
        [string]$Command,
        [string[]]$Arguments
    )

    $previousErrorActionPreference = $ErrorActionPreference
    try {
        # Windows PowerShell can emit native stderr as non-terminating errors.
        $ErrorActionPreference = 'Continue'
        & $Command @Arguments
        $exitCode = $LASTEXITCODE
    }
    catch {
        throw "$Phase could not run. $($_.Exception.Message)"
    }
    finally {
        $ErrorActionPreference = $previousErrorActionPreference
    }

    if ($exitCode -ne 0) {
        throw "$Phase failed with exit code $exitCode."
    }
}

Write-Host 'Restoring backend dependencies...'
Invoke-NativeStep 'Backend restore' dotnet @('restore', (Join-Path $repositoryRoot 'backend/BuildPro.slnx'))

Write-Host 'Installing web dependencies...'
Push-Location (Join-Path $repositoryRoot 'web')
try {
    if (Test-Path -LiteralPath 'package-lock.json') {
        Invoke-NativeStep 'Web dependency installation (npm ci)' npm @('ci')
    }
    else {
        Invoke-NativeStep 'Web dependency installation (npm install)' npm @('install')
    }
}
finally {
    Pop-Location
}

Write-Host 'Fetching Flutter dependencies...'
Push-Location (Join-Path $repositoryRoot 'mobile')
try {
    Invoke-NativeStep 'Flutter dependency retrieval' flutter @('pub', 'get')
}
finally {
    Pop-Location
}
