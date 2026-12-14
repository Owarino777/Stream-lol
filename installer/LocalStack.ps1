function New-ComposeEnvironment {
    param([string]$Address, [hashtable]$Tokens, [bool]$TestStreamOnly, [string]$RiotKey = '')
    if (-not (Test-PrivateIPv4 $Address)) { throw 'Adresse du réseau local invalide. Vérifiez le Wi-Fi.' }
    if (-not $TestStreamOnly -and [string]::IsNullOrWhiteSpace($RiotKey)) { throw 'La partie réelle exige une clé Riot.' }
    if ($TestStreamOnly) { $RiotKey = '' }
    return @{
        COMPOSE_DISABLE_ENV_FILE = '1'
        COMPOSE_PARALLEL_LIMIT = '1'
        ADMIN_TOKEN = $Tokens.ADMIN_TOKEN
        AGENT_TOKEN = $Tokens.AGENT_TOKEN
        MEDIAMTX_PUBLISH_TOKEN = $Tokens.MEDIAMTX_PUBLISH_TOKEN
        RIOT_API_KEY = $RiotKey
        TEST_STREAM_ONLY = $TestStreamOnly.ToString().ToLowerInvariant()
        MEDIAMTX_PUBLIC_URL = "http://$($Address):8889"
        PUBLIC_IP = $Address
        WEB_BIND = $Address
        MEDIA_BIND = $Address
    }
}

# Build, config and down parse the same Compose file. They never need real credentials.
function Get-OfflineEnvironment {
    $placeholders = @{
        ADMIN_TOKEN = 'example-admin-not-for-use'
        AGENT_TOKEN = 'example-agent-not-for-use'
        MEDIAMTX_PUBLISH_TOKEN = 'example-publish-not-for-use'
    }
    return New-ComposeEnvironment '192.168.1.10' $placeholders $true
}

function Invoke-LocalCompose {
    param([ValidateSet('Build','Start','Stop','Uninstall','Config')][string]$Operation,
          [hashtable]$Variables)
    $prefix = "$DockerHostArgument compose -p lolwatch-local -f compose.yaml -f installer/compose.local.yaml"
    if ($Operation -eq 'Start') {
        if (-not $Variables) { throw 'Configuration de démarrage manquante.' }
    }
    elseif (-not $Variables) { $Variables = Get-OfflineEnvironment }
    $command = switch ($Operation) {
        Build     { 'build web' }
        Start     { 'up -d --no-build' }
        Stop      { 'down' }
        Uninstall { 'down -v --rmi local' }
        Config    { 'config --format json' }
    }
    try {
        Invoke-LocalTool 'docker.exe' "$prefix $command" $Variables -TimeoutSeconds 900 -Capture:($Operation -eq 'Config')
    }
    catch {
        switch ($Operation) {
            Build { throw 'Échec de la construction web. Vérifiez Docker Desktop (Linux), Internet, les images .NET et l''espace disque.' }
            Start { throw 'Échec du démarrage. Vérifiez Docker Desktop, les ports 5080, 8889 et 8189 et le téléchargement de MediaMTX. Lancez 3-Arreter.cmd puis 1-Installer.cmd.' }
            Config { throw 'Configuration Compose invalide. Vérifiez les fichiers du dépôt et Docker Compose 2.24.4 ou plus récent.' }
            default { throw 'Nettoyage Docker incomplet. Démarrez Docker Desktop en mode Linux et relancez ce lanceur.' }
        }
    }
}

function Wait-LocalStack {
    param([string]$Address, [bool]$TestStreamOnly)
    Add-Type -AssemblyName System.Net.Http
    $handler = New-Object Net.Http.HttpClientHandler
    $handler.UseProxy = $false
    $handler.AllowAutoRedirect = $false
    $client = New-Object Net.Http.HttpClient($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(2)
    $site = "http://$($Address):5080"
    $relay = "http://$($Address):8889"
    $timeout = [DateTime]::UtcNow.AddSeconds(45)
    try {
        do {
            try {
                $url = "$site/"
                $null = $client.GetStringAsync($url).GetAwaiter().GetResult()
                $url = 'http://127.0.0.1:5080/health'
                $health = $client.GetStringAsync($url).GetAwaiter().GetResult() | ConvertFrom-Json
                $url = "$site/api/public/config"
                $config = $client.GetStringAsync($url).GetAwaiter().GetResult() | ConvertFrom-Json
                if ($health.status -ne 'ok' -or $config.relay -ne $relay -or $config.testStreamOnly -ne $TestStreamOnly) {
                    throw 'Configuration inattendue.'
                }
                # The player page is available before a publisher sends any frames.
                $url = "$relay/test/"
                $null = $client.GetStringAsync($url).GetAwaiter().GetResult()
                return
            }
            catch { Start-Sleep -Seconds 1 }
        } while ([DateTime]::UtcNow -lt $timeout)
        throw "Réponse absente ou incorrecte sur $url. Vérifiez le réseau et les ports Docker. Lancez 3-Arreter.cmd avant de recommencer."
    }
    finally { $client.Dispose() }
}
