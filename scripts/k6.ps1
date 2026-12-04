<#
Runs the k6 load test of PDF infra 3, page 27, inside Docker (Smart App Control blocks unsigned binaries).
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts\k6.ps1 -Url https://app.IP.sslip.io/api/public/load
The route exists only when configure-k8s.ps1 was run with -WithLoadTest.
#>
param(
    [Parameter(Mandatory = $true)][string]$Url
)
$ErrorActionPreference = 'Stop'
if ($Url -notmatch '^https?://[a-z0-9.-]+(:[0-9]{1,5})?/api/public/load$') {
    throw 'Url : https://app.IP.sslip.io/api/public/load (ou http://IP:30080/api/public/load).'
}
$scripts = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$k6Directory = Join-Path (Split-Path -Parent $scripts) 'k6'
& docker run --rm --pull missing --mount "type=bind,source=$k6Directory,target=/scripts,readonly" `
    --env "URL=$Url" grafana/k6:1.4.2 run /scripts/charge.js
exit $LASTEXITCODE
