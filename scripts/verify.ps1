$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repositoryRoot 'backend/BuildPro.slnx'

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

Write-Host 'Restoring and building backend...'
Invoke-NativeStep 'Backend restore' dotnet @('restore', $solution)
Invoke-NativeStep 'Backend Release build' dotnet @('build', $solution, '--configuration', 'Release', '--no-restore')
Invoke-NativeStep 'Backend tests' dotnet @('test', $solution, '--configuration', 'Release', '--no-build')

Write-Host 'Checking web application...'
Push-Location (Join-Path $repositoryRoot 'web')
try {
    Invoke-NativeStep 'Web dependency installation (npm ci)' npm @('ci')
    Invoke-NativeStep 'Web checks (npm run check)' npm @('run', 'check')
}
finally {
    Pop-Location
}

Write-Host 'Checking Flutter application...'
Push-Location (Join-Path $repositoryRoot 'mobile')
try {
    Invoke-NativeStep 'Flutter dependency retrieval' flutter @('pub', 'get')
    Invoke-NativeStep 'Flutter analysis' flutter @('analyze')
    Invoke-NativeStep 'Flutter tests' flutter @('test')
}
finally {
    Pop-Location
}
