param(
    [ValidateRange(1,12)][int]$Heures = 4,
    [switch]$PassThru,
    [hashtable]$ApiContext
)
. "$PSScriptRoot\seance-tools.ps1"

function New-WatchAccessCode([string]$Domain, [string]$Guest, [string]$EncodedPublish, [DateTimeOffset]$ExpiresAt) {
    $ip = $null
    if ($Domain -cnotmatch '\Aapp-([0-9.]+)\.sslip\.io\z' -or
        -not [Net.IPAddress]::TryParse($Matches[1], [ref]$ip) -or
        $ip.AddressFamily -ne 'InterNetwork' -or $ip.ToString() -cne $Matches[1]) {
        throw 'Domaine Kapsule invalide.'
    }
    try { $publish = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($EncodedPublish)) }
    catch { throw 'Encodage de la clé de publication invalide.' }
    if ($Guest -cnotmatch '\A[A-Za-z0-9_-]{32}\z' -or $publish -cnotmatch '\A[A-Za-z0-9_-]{16,256}\z' -or $Guest -ceq $publish) {
        throw 'Clés invalides ou identiques.'
    }
    $json = [ordered]@{
        server = "https://$Domain"
        agentToken = $Guest
        publishToken = $publish
        expiresAt = $ExpiresAt.UtcDateTime.ToString('o')
    } | ConvertTo-Json -Compress
    $payload = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($json))
    return 'LOLWATCH2-' + $payload.TrimEnd('=').Replace('+','-').Replace('/','_')
}

# Dot-sourcing imports only the encoder and helpers for offline checks.
if ($MyInvocation.InvocationName -eq '.') { return }
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0
$kubectl = Get-WatchTool kubectl
$domain = & $kubectl get configmap lol-config -n lol --request-timeout=20s -o 'jsonpath={.data.APP_DOMAIN}'
if ($LASTEXITCODE -ne 0 -or $domain -isnot [string]) { throw 'Domaine du site introuvable.' }
try {
    $encoded = & $kubectl get secret lol-secrets -n lol --request-timeout=20s -o 'jsonpath={.data.MEDIAMTX_PUBLISH_TOKEN}' 2>$null
    if ($LASTEXITCODE -ne 0 -or $encoded -isnot [string]) { throw 'Secret absent.' }
}
catch { throw 'Lecture de la clé de publication impossible.' }

$expires = [DateTimeOffset]::UtcNow.AddHours($Heures)
$guest = New-WatchToken
try {
    $code = New-WatchAccessCode $domain $guest $encoded $expires
    $secret = @{
        apiVersion = 'v1'
        kind = 'Secret'
        metadata = @{ name = 'lol-guest'; namespace = 'lol' }
        type = 'Opaque'
        # Use the persisted fields so server-side apply can track successive rotations.
        data = @{
            GUEST_AGENT_TOKEN = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($guest))
            GUEST_AGENT_EXPIRES_AT = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($expires.UtcDateTime.ToString('o')))
        }
    } | ConvertTo-Json -Depth 4 -Compress
    try {
        $secret | & $kubectl apply --server-side --field-manager=lol-watch -n lol -f - 2>$null | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Secret refusé.' }
    }
    catch { throw 'Renouvellement du Secret lol-guest impossible.' }
    if ($ApiContext) {
        . "$PSScriptRoot\k8s-components.ps1"
        $digest = Get-WatchGuestHash $ApiContext.BaseHash ($secret | ConvertFrom-Json).data
        try {
            $ApiContext.Source.Replace('CONFIG_HASH', $digest) |
                & $kubectl apply --server-side --field-manager=lol-watch -n lol -f - 2>$null | Out-Null
        }
        catch { throw "Clé modifiée, application de l'API impossible." }
    }
    else {
        # Renouvellement manuel indépendant du déploiement, sans relire les autres Secrets.
        & $kubectl rollout restart deployment/api -n lol | Out-Null
    }
    if ($LASTEXITCODE -ne 0) { throw "Clé modifiée, redémarrage de l'API impossible. Relancer access-code.ps1." }
    & $kubectl rollout status deployment/api -n lol --timeout=5m | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Déploiement incomplet. Vérifier les pods de l'API puis relancer access-code.ps1." }
    $code | Copy-WatchSecret
    Write-Host ("Code d'accès copié. Code valable jusqu'à {0:HH:mm} (heure locale)." -f $expires.ToLocalTime())
    if ($PassThru) { return $expires }
}
finally { $guest = $encoded = $code = $secret = $null }
