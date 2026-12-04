param(
    [switch]$TestStreamOnly,
    [ValidateSet('127.0.0.1', '0.0.0.0')][string]$ListenAddress = '127.0.0.1'
)
$ErrorActionPreference = 'Stop'

function Read-ValidatedSecret {
    param([string]$Name, [int]$Minimum, [string[]]$AlreadyUsed = @())
    $candidate = [Environment]::GetEnvironmentVariable($Name, 'Process')
    $pattern = '\A[A-Za-z0-9_-]{' + $Minimum + ',256}\z'
    while ($true) {
        if ($null -ne $candidate) {
            if ($candidate -cmatch $pattern) {
                if (-not ($AlreadyUsed -ccontains $candidate)) { return $candidate }
                Write-Host "$Name doit etre different des autres cles d'acces." -ForegroundColor Yellow
            }
            else {
                Write-Host "$Name refuse : $Minimum a 256 caracteres ; uniquement A-Z, a-z, 0-9, tiret ou underscore. Longueur saisie : $($candidate.Length)." -ForegroundColor Yellow
            }
        }
        $masked = Read-Host "$Name (saisie masquee ; $Minimum caracteres minimum, sans espace ni ponctuation autre que - et _)" -AsSecureString
        $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($masked)
        try { $candidate = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer) }
        finally {
            [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
            $masked.Dispose()
        }
    }
}

function Read-RelayAddress {
    $candidate = [Environment]::GetEnvironmentVariable('MEDIAMTX_PUBLIC_URL', 'Process')
    while ($true) {
        if ($null -ne $candidate) {
            $relay = $null
            $candidate = $candidate.Trim()
            if ([Uri]::TryCreate($candidate, [UriKind]::Absolute, [ref]$relay) -and
                $relay.Scheme -in @('http', 'https') -and $relay.UserInfo.Length -eq 0 -and
                $relay.Query.Length -eq 0 -and $relay.Fragment.Length -eq 0 -and $relay.AbsolutePath -eq '/') {
                return $relay.GetLeftPart([UriPartial]::Authority)
            }
            Write-Host 'Adresse refusee : utilise http://IP_DU_PC:8889 ou une origine HTTPS, sans chemin ni identifiants.' -ForegroundColor Yellow
        }
        $candidate = Read-Host 'Adresse du relais accessible au telephone (exemple http://10.95.130.145:8889)'
    }
}

$projectRoot = Split-Path -Parent $PSScriptRoot
$env:DOTNET_CLI_HOME = Join-Path $projectRoot '.tools\cli-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:ASPNETCORE_URLS = "http://${ListenAddress}:5080"
$env:TEST_STREAM_ONLY = $TestStreamOnly.IsPresent.ToString().ToLowerInvariant()
$secretNames = @('ADMIN_TOKEN', 'AGENT_TOKEN', 'MEDIAMTX_PUBLISH_TOKEN')
if (-not $TestStreamOnly) { $secretNames = @('RIOT_API_KEY') + $secretNames }
$usedAccessTokens = @()
foreach ($secretName in $secretNames) {
    $minimum = if ($secretName -eq 'RIOT_API_KEY') { 1 } else { 16 }
    $accepted = Read-ValidatedSecret -Name $secretName -Minimum $minimum -AlreadyUsed $usedAccessTokens
    [Environment]::SetEnvironmentVariable($secretName, $accepted, 'Process')
    if ($secretName -ne 'RIOT_API_KEY') { $usedAccessTokens += $accepted }
}
$env:MEDIAMTX_PUBLIC_URL = Read-RelayAddress
$dotnetPath = Join-Path $projectRoot '.tools\dotnet\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnetPath)) { $dotnetPath = 'dotnet' }
Push-Location $projectRoot
try {
    & $dotnetPath run --project 'src/LoLWatch.Web/LoLWatch.Web.csproj' --configuration Release --property:UseAppHost=false
    exit $LASTEXITCODE
}
finally { Pop-Location }
