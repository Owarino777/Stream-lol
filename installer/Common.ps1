$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0

$ProjectRoot = Split-Path -Parent $PSScriptRoot
$BuildDir = Join-Path $PSScriptRoot '.build'
$AgentDll = Join-Path $BuildDir 'bin\LoLWatch.Agent\release\LoLWatch.Agent.dll'
$StateDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'LoLWatch'
$SecretsFile = Join-Path $StateDir 'secrets.dat'
$AgentRecord = Join-Path $StateDir 'agent.json'
$FirewallRecord = Join-Path $StateDir 'firewall.id'
$DefaultLockfile = 'C:\Riot Games\League of Legends\lockfile'
$LeaguePathFile = Join-Path $StateDir 'league-path.txt'
$DockerHostArgument = '--host npipe:////./pipe/dockerDesktopLinuxEngine'
$TokenNames = @('ADMIN_TOKEN', 'AGENT_TOKEN', 'MEDIAMTX_PUBLISH_TOKEN')

# Keep credentials out of the parent environment and of unrelated child processes.
function New-LocalProcessInfo {
    param([string]$Executable, [string]$Arguments, [hashtable]$Variables = @{})
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $Executable
    $info.Arguments = $Arguments
    $info.WorkingDirectory = $ProjectRoot
    $info.UseShellExecute = $false
    $environment = $info.EnvironmentVariables
    foreach ($key in @($environment.Keys)) {
        if ($key -in $TokenNames -or $key -in @('RIOT_API_KEY','OBS_PASSWORD','OBS_SCENE','TEST_STREAM_ONLY') -or
            $key -match '^(COMPOSE_|DOCKER_|BUILDX_|BUILDKIT_)') {
            $environment.Remove($key)
        }
    }
    $environment['DOTNET_CLI_HOME'] = Join-Path $ProjectRoot '.tools\cli-home'
    $environment['DOTNET_CLI_TELEMETRY_OPTOUT'] = '1'
    $environment['DOTNET_NOLOGO'] = '1'
    $environment['DOTNET_PROCESSOR_COUNT'] = '2'
    $environment['DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE'] = 'true'
    foreach ($key in $Variables.Keys) { $environment[$key] = $Variables[$key] }
    return $info
}

function Invoke-LocalTool {
    param([string]$Executable, [string]$Arguments, [hashtable]$Variables = @{},
          [int]$TimeoutSeconds = 30, [switch]$Capture)
    $info = New-LocalProcessInfo $Executable $Arguments $Variables
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($info)
    try {
        # Drain both pipes, including Docker diagnostics, without logging environment values.
        if ($Capture) { $output = $process.StandardOutput.ReadToEndAsync() }
        else { $output = $process.StandardOutput.BaseStream.CopyToAsync([IO.Stream]::Null) }
        $errors = $process.StandardError.BaseStream.CopyToAsync([IO.Stream]::Null)
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            $process.Kill()
            throw 'Délai dépassé. Vérifiez Docker Desktop et les prérequis avant de réessayer.'
        }
        $null = $errors.GetAwaiter().GetResult()
        if ($process.ExitCode -ne 0) { throw 'Commande locale en échec.' }
        if ($Capture) { return $output.GetAwaiter().GetResult().Trim() }
        $null = $output.GetAwaiter().GetResult()
    }
    finally { $process.Dispose() }
}

function Get-DotnetSdk {
    $required = (Get-Content -LiteralPath (Join-Path $ProjectRoot 'global.json') -Raw | ConvertFrom-Json).sdk.version
    $candidates = @(Join-Path $ProjectRoot '.tools\dotnet\dotnet.exe')
    $candidates += @(Get-Command dotnet.exe -CommandType Application -All -ErrorAction SilentlyContinue |
        Select-Object -ExpandProperty Source)
    foreach ($candidate in $candidates) {
        if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) { continue }
        try {
            # Running from ProjectRoot lets the resolver enforce global.json (latestPatch).
            $version = Invoke-LocalTool $candidate '--version' -Capture
            if ($version -match '^10\.0\.\d+$' -and [version]$version -ge [version]$required) {
                return [pscustomobject]@{ Path = $candidate; Version = $version }
            }
        }
        catch { continue }
    }
    throw "Installez le SDK .NET $required x64 depuis https://dotnet.microsoft.com/fr-fr/download/dotnet/10.0"
}

function Test-PrivateIPv4 {
    param([string]$Address)
    $parsed = $null
    if (-not [Net.IPAddress]::TryParse($Address, [ref]$parsed) -or
        $parsed.AddressFamily -ne 'InterNetwork' -or $parsed.ToString() -cne $Address) { return $false }
    $bytes = $parsed.GetAddressBytes()
    return $bytes[0] -eq 10 -or ($bytes[0] -eq 192 -and $bytes[1] -eq 168) -or
        ($bytes[0] -eq 172 -and $bytes[1] -ge 16 -and $bytes[1] -le 31)
}

function Get-LanAddress {
    $interfaces = [Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() |
        Where-Object { $_.OperationalStatus -eq 'Up' -and $_.NetworkInterfaceType -in @('Wireless80211','Ethernet','GigabitEthernet') } |
        Sort-Object { $_.NetworkInterfaceType -ne 'Wireless80211' }
    foreach ($adapter in $interfaces) {
        $properties = $adapter.GetIPProperties()
        $gateway = $properties.GatewayAddresses | Where-Object {
            $_.Address.AddressFamily -eq 'InterNetwork' -and $_.Address.ToString() -ne '0.0.0.0'
        }
        if (-not $gateway) { continue }
        foreach ($unicast in $properties.UnicastAddresses) {
            $address = $unicast.Address.ToString()
            if (Test-PrivateIPv4 $address) { return $address }
        }
    }
    throw 'Connectez le PC au Wi-Fi privé du téléphone avec une passerelle IPv4 et une adresse 10.x, 172.16-31.x ou 192.168.x.'
}

function Write-LauncherError {
    param($Failure)
    # Display only messages explicitly thrown by these scripts.
    if ($Failure.FullyQualifiedErrorId -ceq $Failure.Exception.Message) {
        Write-Host "Erreur - $($Failure.Exception.Message)" -ForegroundColor Red
    }
    else {
        Write-Host "Erreur locale dans $(Split-Path -Leaf $Failure.InvocationInfo.ScriptName), ligne $($Failure.InvocationInfo.ScriptLineNumber). Vérifiez les droits du compte et relancez 1-Installer.cmd." -ForegroundColor Red
    }
}
