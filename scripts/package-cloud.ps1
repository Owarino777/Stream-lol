$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$target = Join-Path $projectRoot '.tools\cloud-source.tar.gz'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
Push-Location $projectRoot
try {
    & tar.exe --exclude=bin --exclude=obj --exclude=data --exclude=.env --exclude='.env.*' -czf $target global.json Directory.Build.props NuGet.Config Dockerfile .dockerignore compose.yaml compose.https.yaml deploy src/LoLWatch.Core src/LoLWatch.Web
    if ($LASTEXITCODE -ne 0) { throw 'La creation de l archive a echoue.' }
    Write-Host "Archive creee : $target"
}
finally { Pop-Location }
