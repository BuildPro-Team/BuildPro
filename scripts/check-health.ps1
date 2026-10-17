param(
    [string]$ApiBaseUrl = 'http://localhost:5090'
)

$ErrorActionPreference = 'Stop'
$baseUrl = $ApiBaseUrl.TrimEnd('/')
$health = Invoke-RestMethod -Uri "$baseUrl/api/v1/health" -Method Get

if ($health.status -ne 'healthy') {
    throw "BuildPro API returned unexpected status '$($health.status)'."
}

$health
