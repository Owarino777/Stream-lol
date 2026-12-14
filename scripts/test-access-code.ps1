# No cluster, clipboard, user secrets or launcher. Only fictitious values and a temporary file.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0
. "$PSScriptRoot\access-code.ps1"

$domain = 'app.192.0.2.10.sslip.io'
$directory = Join-Path ([IO.Path]::GetTempPath()) "lolwatch-$([Guid]::NewGuid().ToString('N'))"
$null = [IO.Directory]::CreateDirectory($directory)
$file = Join-Path $directory 'acces'
try {
    foreach ($length in 16,32,256) {
        $agent = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('A' * $length))
        $publish = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('_' * $length))
        [IO.File]::WriteAllText($file, (New-WatchAccessCode $domain $agent $publish))
        $code = [IO.File]::ReadAllText($file)
        if ($code -cnotmatch '\ALOLWATCH1-([A-Za-z0-9_-]+)\z') { throw 'Format du code incorrect.' }
        $base64 = $Matches[1].Replace('-','+').Replace('_','/')
        $base64 += '=' * ((4 - $base64.Length % 4) % 4)
        $json = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($base64)) | ConvertFrom-Json
        if (($json.PSObject.Properties.Name -join ',') -cne 'server,agentToken,publishToken' -or
            $json.server -cne "https://$domain" -or $json.agentToken -cne ('A' * $length) -or
            $json.publishToken -cne ('_' * $length)) { throw 'Contenu incorrect ou donnée supplémentaire.' }
    }
    foreach ($badDomain in 'app.300.0.2.10.sslip.io',"$domain/page","$domain@host.invalid",'http://127.0.0.1') {
        $rejected = $false
        try { $null = New-WatchAccessCode $badDomain $agent $publish } catch { $rejected = $true }
        if (-not $rejected) { throw 'Domaine invalide accepté.' }
    }
    foreach ($badToken in $agent,'!','YQ==') {
        $rejected = $false
        try { $null = New-WatchAccessCode $domain $agent $badToken } catch { $rejected = $true }
        if (-not $rejected) { throw 'Clés identiques ou invalides acceptées.' }
    }
    Write-Host '[OK] Codes factices, lecture, clés distinctes, origine HTTPS et champs autorisés.'
}
finally {
    if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }
    [IO.Directory]::Delete($directory)
}
