# Le processus de test joue le client du gestionnaire, sans exécuter Docker.
param([switch]$Probe)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0
. "$PSScriptRoot/deploiement-platform.ps1"
. "$PSScriptRoot/deploiement-registry.ps1"
$registry = 'registry.example.invalid'
$LoLWatchSecrets = @{ SCW_SECRET_KEY = '0' * 36 }
if ($Probe) {
    $PSNativeCommandUseErrorActionPreference = $false
    $helper = if ((Get-WatchPlatform) -eq 'Windows') { "$PSScriptRoot/docker-credential-lolwatch.cmd" }
        else { "$env:DOCKER_CONFIG/docker-credential-lolwatch" }
    $wrong = 'another.example.invalid' | & $helper get
    if ($LASTEXITCODE -eq 0 -or $wrong -cne 'credentials not found in native keychain') { exit 1 }
    $response = $registry | & $helper get | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0 -or $response.Username -cne 'nologin' -or
        $response.Secret -cne $LoLWatchSecrets.SCW_SECRET_KEY) { exit 1 }
    exit 0
}

function Get-WatchApplication([string]$Name) {
    if ($Name -ne 'docker') { throw 'Application inattendue.' }
    return [Diagnostics.Process]::GetCurrentProcess().MainModule.FileName
}
$dockerEndpoint = 'unix:///simulation.sock'
foreach ($verb in 'login','push','logout') {
    $config = Join-Path ([IO.Path]::GetTempPath()) "LoL Watch $([Guid]::NewGuid().ToString('N'))"
    $null = [IO.Directory]::CreateDirectory($config)
    try {
        $start = New-WatchRegistryStart $config $registry @($verb, $registry)
        $key = $LoLWatchSecrets.SCW_SECRET_KEY
        if ($start.Arguments.Contains($key) -or ($start.EnvironmentVariables.Values -join '|').Contains($key) -or
            $start.RedirectStandardInput -ne ($verb -eq 'login') -or
            $start.EnvironmentVariables.ContainsKey('LOLWATCH_REGISTRY_PIPE') -ne ($verb -eq 'push')) {
            throw 'Transport des identifiants Docker incorrect.'
        }
        if ($verb -eq 'push') {
            $start.Arguments = '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "{0}" -Probe' -f $PSCommandPath
            Invoke-WatchRegistryProcess $start
        }
        if ([IO.File]::ReadAllText("$config/config.json") -cne '{"credsStore":"lolwatch"}') {
            throw 'Configuration Docker inattendue.'
        }
    }
    finally {
        [IO.File]::Delete("$config/docker-credential-lolwatch")
        [IO.File]::Delete("$config/config.json")
        [IO.Directory]::Delete($config)
    }
}
Write-Host '[OK] Registre isolé, clé absente des arguments, de la configuration et de l''environnement, canal local et refus d''un autre registre.'
