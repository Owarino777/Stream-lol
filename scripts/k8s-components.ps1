# Construction déterministe des modèles de pods. Aucun appel réseau au chargement.
function Get-WatchDigest([string]$Text) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $digest = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text))
        return [BitConverter]::ToString($digest).Replace('-', '').ToLowerInvariant()
    }
    finally { $sha.Dispose() }
}

function Get-WatchTemplateDigest($Values) {
    # Reproduire les échappements JSON de 5.1 pour garder les empreintes des pods
    # existants quand un autre poste reprend la mise à jour sous PowerShell 7.
    $json = $Values | ConvertTo-Json -Compress
    return Get-WatchDigest ($json.Replace('<','\u003c').Replace('>','\u003e').Replace('&','\u0026').Replace("'","\u0027"))
}

function ConvertTo-WatchBase64([string]$Text) {
    return [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($Text))
}

function ConvertFrom-WatchBase64([string]$Text) {
    try { return [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($Text)) }
    catch { throw 'Encodage de Secret invalide.' }
}

function Get-WatchGuestHash([string]$BaseHash, $Guest) {
    $guestKeys = [ordered]@{
        api = $BaseHash
        token = Get-WatchDigest $Guest.GUEST_AGENT_TOKEN
        expiry = Get-WatchDigest $Guest.GUEST_AGENT_EXPIRES_AT
    }
    return Get-WatchDigest ($guestKeys | ConvertTo-Json -Compress)
}

function Expand-WatchCaddyStorage([string]$Source) {
    $script = [IO.File]::ReadAllText("$PSScriptRoot/../k8s/caddy-storage.py").Replace([string][char]13, '').TrimEnd()
    if (-not $script -or -not $Source.Contains('    CADDY_STORAGE_SCRIPT')) { throw 'Script de stockage Caddy absent.' }
    return $Source.Replace('    CADDY_STORAGE_SCRIPT', ($script -replace '(?m)^(?=.)', '    '))
}

function New-WatchComponent([ValidateSet('api','mediamtx','caddy')][string]$Name, [string]$Source,
        $Config, $Secrets, $Guest, $Prometheus) {
    # Ne pas inclure le Service, les replicas, la stratégie ou les commentaires du manifeste.
    # Le modèle inclut les images et les commandes des initContainers. Les fichiers montés
    # sont copiés au démarrage dans un emptyDir, donc leur contenu doit également compter.
    $source = $Source.Replace([string][char]13, '')
    if ($Name -eq 'caddy') { $source = Expand-WatchCaddyStorage $source }
    $documents = $source -split '(?m)^---\s*\n'
    $workload = @($documents -cmatch '(?m)^kind: (Deployment|DaemonSet)$')
    $template = [regex]::Match($workload[0], '(?ms)^  template:\n(.+)').Groups[1].Value
    $marker = '      annotations:' + [char]10 + '        lol-watch/config-hash: "CONFIG_HASH"' + [char]10
    if ($workload.Count -ne 1 -or -not $template.Contains($marker)) { throw "Modèle de pod $Name invalide." }
    $values = [ordered]@{
        template = ($template.Replace($marker, '') -replace '(?m)^ +#[^\n]*\n', '').TrimEnd()
        RELAY_URL_TEMPLATE = $Config.RELAY_URL_TEMPLATE
    }
    if ($Name -eq 'api') {
        # En découverte Kubernetes avec PostgreSQL, l'API ignore l'origine statique
        # et le fichier de sessions. La clé du registre ne sert qu'au kubelet.
        foreach ($key in 'MAX_ACTIVE_SESSIONS','LOAD_TEST_ROUTE','TEST_STREAM_ONLY') { $values[$key] = $Config.$key }
        foreach ($key in 'ADMIN_TOKEN','AGENT_TOKEN','MEDIAMTX_PUBLISH_TOKEN','DATABASE_URL','RIOT_API_KEY') {
            if ($key -eq 'RIOT_API_KEY' -and $Config.TEST_STREAM_ONLY -eq 'true') { continue }
            $values[$key] = Get-WatchDigest $Secrets.$key
        }
    }
    else {
        $values.APP_DOMAIN = $Config.APP_DOMAIN
        $files = [regex]::Match($documents[0], '(?ms)^data:\n(.+)').Groups[1].Value
        if (-not $files) { throw "Fichiers de configuration de $Name absents." }
        $values.files = ($files -replace '(?m)^ +#[^\n]*\n', '').TrimEnd()
        if ($Name -eq 'caddy') {
            foreach ($key in 'PUBLIC_IP','GRAFANA_DOMAIN','PROMETHEUS_DOMAIN') { $values[$key] = $Config.$key }
            $values.PROMETHEUS_HASH = Get-WatchDigest $Prometheus.hash
        }
    }
    $base = Get-WatchTemplateDigest $values
    $hash = if ($Name -eq 'api') { Get-WatchGuestHash $base $Guest } else { $base }
    return @{
        BaseHash = $base
        Hash = $hash
        Manifest = $source.Replace('CONFIG_HASH', $hash)
        LegacyManifest = $source.Replace($marker, '')
        OtherDocuments = ($documents -cnotmatch '(?m)^kind: (Deployment|DaemonSet)$') -join "---$([char]10)"
        Resource = $(if ($Name -eq 'caddy') { 'daemonset/caddy' } else { "deployment/$Name" })
    }
}

function Test-WatchImages($Component, $Live) {
    # Un changement manuel d'image peut avoir conservé l'ancienne annotation.
    $pod = $Live.spec.template.spec
    foreach ($container in @($pod.initContainers) + @($pod.containers)) {
        if ($container -and -not $Component.Manifest.Contains("image: $($container.image)$([char]10)")) { return $false }
    }
    return $true
}

# La lecture ne doit jamais laisser passer du JSON ou un diagnostic contenant des Secrets.
function Get-WatchResource([string]$Resource) {
    try {
        $raw = & $kubectl get $Resource -n lol --ignore-not-found --request-timeout=20s -o json 2>$null
        if ($LASTEXITCODE -ne 0) { throw }
        if ($raw) { return ($raw | Out-String | ConvertFrom-Json) }
    }
    catch { throw "Lecture de lol/$Resource impossible. Vérifier le kubeconfig et les droits." }
}

function Test-WatchLegacyComponent($Component, $Live) {
    # Ajouter la première annotation remplacerait à lui seul tous les pods. Comparer
    # côté serveur les objets sans cette annotation, valeurs par défaut comprises.
    foreach ($doc in ($Component.LegacyManifest -split '(?m)^---\s*\n')) {
        if ($doc -notmatch '(?m)^kind: (Deployment|DaemonSet|ConfigMap)$') { continue }
        $isConfig = $Matches[1] -eq 'ConfigMap'
        try {
            $raw = $doc | & $kubectl apply --server-side --dry-run=server --field-manager=lol-watch -n lol -f - -o json 2>$null
            if ($LASTEXITCODE -ne 0 -or -not $raw) { throw }
            $preview = $raw | Out-String | ConvertFrom-Json
        }
        catch { throw "Comparaison impossible pour $($Component.Resource). Aucun changement appliqué." }
        if ($isConfig) {
            $current = (Get-WatchResource "configmap/$($preview.metadata.name)").data
            $expected = $preview.data
        }
        else {
            $current = $Live.spec.template
            $expected = $preview.spec.template
        }
        if (-not $expected -or ($current | ConvertTo-Json -Compress -Depth 60) -cne
            ($expected | ConvertTo-Json -Compress -Depth 60)) { return $false }
    }
    return $true
}

function Get-WatchPodSessions {
    # Secours si l'ancien site n'a plus de certificat. Le pod utilise son propre jeton.
    # Le script fixe passe par stdin. printf est interne à bash, la requête HTTP/1.0
    # reste sur la boucle locale et la fermeture délimite la réponse sans chunks.
    $probe = 'exec 3<>/dev/tcp/127.0.0.1/8080; builtin printf ''GET /api/admin/sessions HTTP/1.0\r\nHost: localhost\r\nAuthorization: Bearer %s\r\n\r\n'' "$ADMIN_TOKEN" >&3; cat <&3 #'
    $raw = $probe | & $kubectl exec -i -n lol deployment/api -c api --request-timeout=20s '--' timeout 15 bash -seu 2>$null
    if ($LASTEXITCODE -ne 0) { throw 'API locale inaccessible.' }
    $response = ($raw -join [char]10) -split "\n\n", 2
    if ($response.Count -ne 2 -or $response[0] -cnotmatch '\AHTTP/1\.[01] 200 ') { throw 'Réponse locale incorrecte.' }
    return $response[1]
}

function Assert-WatchSessions($Config, $Secrets, [bool]$Interrupt, [switch]$AccepterCoupure, [switch]$DomainChange) {
    Assert-WatchDomains $Config
    # Une IP sslip.io rendue au fournisseur peut déjà pointer sur un autre serveur.
    $nodes = & $kubectl get nodes --request-timeout=20s -o json | Out-String | ConvertFrom-Json
    $addresses = $nodes.items.status.addresses | Where-Object type -eq 'ExternalIP'
    if ($LASTEXITCODE -ne 0 -or $Config.PUBLIC_IP -notin $addresses.address) {
        throw "L'adresse du site ne correspond à aucun worker du cluster."
    }
    $uri = "https://$($Config.APP_DOMAIN)/api/admin/sessions"
    try {
        $admin = ConvertFrom-WatchBase64 $Secrets.ADMIN_TOKEN
        if ($admin -cnotmatch '\A[A-Za-z0-9_-]{16,256}\z') { throw }
        try {
            if (Get-Variable LoLWatchSimulation -ValueOnly -ErrorAction SilentlyContinue) {
                $body = Get-SimulatedSessions $uri $admin
            }
            else {
                $response = Invoke-WebRequest -UseBasicParsing -Method Get -Uri $uri -TimeoutSec 15 -MaximumRedirection 0 -Headers @{ Authorization = "Bearer $admin" }
                if ($response.StatusCode -ne 200) { throw }
                $body = $response.Content
                if ($body -is [byte[]]) { $body = [Text.Encoding]::UTF8.GetString($body) }
            }
        }
        catch {
            # Ne jamais contourner un refus HTTP ou une redirection de l'ancien site.
            if (-not $DomainChange -or $_.Exception.Response) { throw }
            Write-Warning "Ancien site inaccessible. Contrôle des sessions depuis le pod API."
            $body = Get-WatchPodSessions
        }
        if ($body -notmatch '^\s*\[') { throw }
        $sessions = ('{"items":' + $body + '}' | ConvertFrom-Json).items
        if ($sessions -isnot [array]) { throw }
        foreach ($session in $sessions) {
            if ($session.id -notmatch '\A[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}\z' -or
                $session.state -cnotin 'Queued','Starting','Streaming','Stopping','Completed','Failed') { throw }
        }
    }
    catch { throw 'Impossible de vérifier les sessions en cours. Vérifier le site et le Secret lol-secrets.' }
    finally { $admin = $null }

    $active = @($sessions | Where-Object { $_.state -in 'Starting','Streaming','Stopping' })
    Write-Host "Diffusions en cours : $($active.Count)"
    foreach ($session in $active) { Write-Host "  $($session.id)  $($session.state)" }
    if (-not $Interrupt) { Write-Host 'MediaMTX reste en place. Les diffusions en cours continuent.' }
    elseif ($active.Count -and -not $AccepterCoupure) {
        throw 'MediaMTX doit être remplacé. Attendre la fin des diffusions ou relancer avec -AccepterCoupure.'
    }
    else { Write-Warning 'Le remplacement de MediaMTX coupe les diffusions sur les relais concernés.' }
}
