# No cluster, clipboard, user secrets or launcher.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0
. "$PSScriptRoot/access-code.ps1"

$domain = 'app-192.0.2.10.sslip.io'
$expires = [DateTimeOffset]::Parse('2026-12-14T20:00:00+01:00')
$agent = New-WatchToken
if ($agent -cnotmatch '^[A-Za-z0-9_-]{32}$' -or $agent -ceq (New-WatchToken)) { throw 'Génération incorrecte.' }
& {
    foreach ($length in 16,32,256) {
        $publish = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('_' * $length))
        $code = New-WatchAccessCode $domain $agent $publish $expires
        if ($code -cnotmatch '\ALOLWATCH2-([A-Za-z0-9_-]+)\z') { throw 'Format du code incorrect.' }
        $base64 = $Matches[1].Replace('-','+').Replace('_','/')
        $base64 += '=' * ((4 - $base64.Length % 4) % 4)
        $payload = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($base64))
        $json = $payload | ConvertFrom-Json
        if (($json.PSObject.Properties.Name -join ',') -cne 'server,agentToken,publishToken,expiresAt' -or
            $json.server -cne "https://$domain" -or $json.agentToken -cne $agent -or
            -not $payload.Contains('"expiresAt":"2026-12-14T19:00:00.0000000Z"') -or
            $json.publishToken -cne ('_' * $length)) { throw 'Contenu incorrect ou donnée supplémentaire.' }
    }
    foreach ($badDomain in 'app-300.0.2.10.sslip.io','app.192.0.2.10.sslip.io',"$domain/page","$domain@host.invalid",'http://127.0.0.1',
            'appABC-192.0.2.10.sslip.io','app123456789-192.0.2.10.sslip.io','appa-b-192.0.2.10.sslip.io') {
        $rejected = $false
        try { $null = New-WatchAccessCode $badDomain $agent $publish $expires } catch { $rejected = $true }
        if (-not $rejected) { throw 'Domaine invalide accepté.' }
    }
    if (Test-WatchAppDomain 'applive-192.0.2.10.sslip.io' '192.0.2.11') { throw 'IP incohérente acceptée.' }
    foreach ($badToken in [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($agent)),'!','YQ==') {
        $rejected = $false
        try { $null = New-WatchAccessCode $domain $agent $badToken $expires } catch { $rejected = $true }
        if (-not $rejected) { throw 'Clés identiques ou invalides acceptées.' }
    }
    Write-Host '[OK] Codes factices, lecture, clés distinctes, origine HTTPS et champs autorisés.'
}
