<#
Timestamped observations of the HPA (PDF infra 3, page 27: "deux observations datées").
Prints every 15 s the HPA line (CPU measured / target, desired replicas) and the API pods Ready,
and appends the same lines to .tools\hpa-observations.log (ignored by Git) for the report.
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts\watch-hpa.ps1 -Minutes 10
#>
param([int]$Minutes = 10)
$ErrorActionPreference = 'Stop'
$scripts = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$kubectl = Join-Path $scripts 'kubectl.ps1'
$log = Join-Path (Split-Path -Parent $scripts) '.tools\hpa-observations.log'
$end = (Get-Date).AddMinutes($Minutes)
while ((Get-Date) -lt $end) {
    $time = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'
    $hpa = (& $kubectl get hpa api -n lol --no-headers | Out-String).Trim()
    $pods = @(& $kubectl get pods -n lol -l app=api --no-headers | Where-Object { $_ -match '\s1/1\s+Running' }).Count
    $line = "$time | $hpa | pods api Ready : $pods"
    Write-Host $line
    Add-Content -LiteralPath $log -Value $line -Encoding utf8
    Start-Sleep -Seconds 15
}
