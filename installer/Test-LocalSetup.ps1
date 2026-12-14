# Offline checks only. Never read or replace the user's installation secrets.
. "$PSScriptRoot\Common.ps1"
. "$PSScriptRoot\Secrets.ps1"
. "$PSScriptRoot\LocalStack.ps1"
. "$PSScriptRoot\Lifecycle.ps1"

foreach ($address in '10.0.0.1','172.16.0.1','172.31.255.254','192.168.0.2') {
    if (-not (Test-PrivateIPv4 $address)) { throw 'Adresse privée refusée.' }
}
foreach ($address in '0.0.0.0','127.0.0.1','172.15.0.1','172.32.0.1','169.254.1.1','8.8.8.8','10.1','::1','localhost') {
    if (Test-PrivateIPv4 $address) { throw 'Adresse inappropriée acceptée pour le téléphone.' }
}
Write-Host '[OK] Bornes des plages IPv4 privées.'

$folder = Join-Path ([IO.Path]::GetTempPath()) "lolwatch-$([Guid]::NewGuid().ToString('N'))"
$null = [IO.Directory]::CreateDirectory($folder)
$file = Join-Path $folder 'secrets.dat'
try {
    Initialize-WatchTokens $file
    $before = [IO.File]::ReadAllText($file)
    $tokens = Read-WatchTokens $file
    Initialize-WatchTokens $file
    if ([IO.File]::ReadAllText($file) -cne $before) { throw 'Jetons remplacés.' }
    $again = Read-WatchTokens $file
    if (@($tokens.Values | Sort-Object -Unique).Count -ne 3) { throw 'Jetons identiques.' }
    foreach ($name in $TokenNames) {
        if ($tokens[$name] -cnotmatch '\A[A-Za-z0-9_-]{32}\z' -or
            $before.Contains($tokens[$name]) -or $again[$name] -cne $tokens[$name]) {
            throw 'Stockage des jetons non conforme.'
        }
    }
    [IO.File]::WriteAllText($file, '{}')
    $rejected = $false
    try { Initialize-WatchTokens $file } catch { $rejected = $true }
    if (-not $rejected -or [IO.File]::ReadAllText($file) -ne '{}') { throw 'Fichier endommagé écrasé.' }
    Write-Host '[OK] DPAPI, format, unicité, relecture et préservation du fichier.'
}
finally {
    if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }
    [IO.Directory]::Delete($folder)
}

$sample = Get-OfflineEnvironment
$rejected = $false
try { $null = New-ComposeEnvironment '172.20.1.2' $sample $false } catch { $rejected = $true }
if (-not $rejected) { throw 'Clé Riot absente en partie réelle.' }
Write-Host '[OK] Partie réelle sans clé refusée.'

$exe = 'C:\Program Files\dotnet\dotnet.exe'
$info = New-AgentProcessInfo $exe $DefaultLockfile $sample
$line = '"{0}" {1}' -f $exe, $info.Arguments
if (-not (Test-AgentCommand $exe $line $info.Arguments) -or
    (Test-AgentCommand $exe ($line + ' --help') $info.Arguments) -or
    (Test-AgentCommand $exe $line.Replace($AgentDll,'other.dll') $info.Arguments.Replace($AgentDll,'other.dll'))) {
    throw 'Contrôle de la commande agent incorrect.'
}
foreach ($key in 'ADMIN_TOKEN','OBS_PASSWORD','RIOT_API_KEY') {
    if ($info.EnvironmentVariables.ContainsKey($key)) { throw 'Variable indésirable dans le processus agent.' }
}
foreach ($key in 'AGENT_TOKEN','MEDIAMTX_PUBLISH_TOKEN') {
    if ($info.EnvironmentVariables[$key] -cne $sample[$key] -or $line.Contains($sample[$key])) {
        throw 'Transmission incorrecte des jetons factices.'
    }
}
Write-Host "[OK] Identité et environnement de l'agent, sans démarrage."

foreach ($testMode in $true, $false) {
    $variables = New-ComposeEnvironment '172.20.1.2' $sample $testMode 'example-riot-not-for-use'
    $config = Invoke-LocalCompose Config $variables | ConvertFrom-Json
    $web = $config.services.web
    $media = $config.services.mediamtx
    $ports = @($web.ports + $media.ports | ForEach-Object { "$($_.host_ip):$($_.published):$($_.target)/$($_.protocol)" })
    $expected = @('127.0.0.1:5080:8080/tcp','172.20.1.2:5080:8080/tcp','172.20.1.2:8889:8889/tcp',
        '172.20.1.2:8189:8189/tcp','172.20.1.2:8189:8189/udp')
    if (Compare-Object $expected $ports) { throw 'Ports inattendus.' }
    $key = if ($testMode) { '' } else { 'example-riot-not-for-use' }
    if ($config.name -ne 'lolwatch-local' -or $web.cpus -ne 2 -or $media.cpus -ne 2 -or
        $web.environment.RIOT_API_KEY -cne $key -or
        $web.environment.TEST_STREAM_ONLY -cne $testMode.ToString().ToLowerInvariant() -or
        $web.environment.MEDIAMTX_PUBLIC_URL -ne 'http://172.20.1.2:8889' -or
        $media.environment.MTX_WEBRTCADDITIONALHOSTS -ne '172.20.1.2' -or
        $media.environment.MTX_WEBRTCALLOWORIGINS -ne 'http://172.20.1.2:8889,http://172.20.1.2:5080') {
        throw 'Environnement Compose inattendu.'
    }
    foreach ($name in $TokenNames) {
        if ($web.environment.$name -cne $sample[$name] -or $media.environment.PSObject.Properties[$name]) {
            throw 'Mauvaise distribution des jetons factices.'
        }
    }
    Write-Host "[OK] Rendu Compose, ports et variables pour TEST_STREAM_ONLY=$testMode."
}
