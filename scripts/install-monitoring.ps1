# Installation, mise a jour ou retrait de la supervision du cluster Kapsule.
param([switch]$Uninstall, [switch]$DeferCaddyRestart, [switch]$UpdateExisting)
$ErrorActionPreference = 'Stop'
if ($UpdateExisting -and $Uninstall) { throw 'Choisir entre mise a jour et retrait de la supervision.' }
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$scripts = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
. "$scripts\deploiement-tools.ps1"
$kubectl = Get-WatchTool kubectl
$helm = Get-WatchTool helm
$dashboard = Join-Path (Split-Path -Parent $scripts) 'k8s\monitoring\dashboard-lol-watch.json'

function Invoke-MonitoringHelm {
    & $helm @args
    if ($LASTEXITCODE -ne 0) { throw "Echec de Helm ($($args[0])). Consulter le message ci-dessus." }
}

function Restart-MonitoringCaddy {
    if ($Uninstall) {
        # Fermer les routes meme si la configuration locale n'est plus disponible.
        & $kubectl rollout restart daemonset/caddy -n lol | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Redemarrage de Caddy refuse apres retrait du Secret prometheus-auth.' }
    }
    else {
        # Installation manuelle : recharger le Secret et son empreinte en un seul remplacement.
        . "$scripts\k8s-components.ps1"
        $source = [IO.File]::ReadAllText((Join-Path (Split-Path -Parent $scripts) 'k8s\caddy.yaml'))
        $caddy = New-WatchComponent caddy $source $domains $null $null $hashData
        Write-Host 'Caddy : les lecteurs connectes continuent sur 8189. Les nouveaux chargements attendent quelques secondes.'
        try {
            # Ancien deploiement : le compte caddy et son Secret doivent preceder le DaemonSet.
            [IO.File]::ReadAllText("$scripts\..\k8s\rbac.yaml") |
                & $kubectl apply --server-side --field-manager=lol-watch -n lol -f - 2>$null | Out-Null
            if ($LASTEXITCODE -ne 0) { throw }
            $caddy.Manifest | & $kubectl apply --server-side --field-manager=lol-watch -n lol -f - 2>$null | Out-Null
            if ($LASTEXITCODE -ne 0) { throw }
        }
        catch { throw 'Application de la configuration de Caddy refusee.' }
    }
    & $kubectl rollout status daemonset/caddy -n lol --timeout=5m | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Redemarrage de Caddy incomplet. Verifier les pods dans lol.' }
}

function Get-MonitoringCrd {
    # Liste de desinstallation de kube-prometheus-stack 96.2.1.
    $kinds = @('alertmanagerconfigs', 'alertmanagers', 'podmonitors', 'probes', 'prometheusagents',
        'prometheuses', 'prometheusrules', 'scrapeconfigs', 'servicemonitors', 'thanosrulers')
    $names = & $kubectl get crd @args -o name
    if ($LASTEXITCODE -ne 0) { throw 'Lecture des CRD de supervision impossible.' }
    $names | Where-Object { $_ -match '/([a-z]+)\.monitoring\.coreos\.com$' -and $Matches[1] -in $kinds }
}

function Set-MonitoringDashboard([string]$Json) {
    # Fournir le JSON tel quel au sidecar, y compris les legendes Grafana entre doubles accolades.
    @{
        apiVersion = 'v1'
        kind = 'ConfigMap'
        metadata = @{ name = 'dashboard-lol-watch'; namespace = 'obs'; labels = @{ grafana_dashboard = '1' } }
        data = @{ 'dashboard-lol-watch.json' = $Json }
    } | ConvertTo-Json -Depth 5 -Compress | & $kubectl apply --server-side --field-manager=lol-watch -f -
    if ($LASTEXITCODE -ne 0) { throw 'Application du tableau de bord Grafana impossible.' }
}

function Get-MonitoringStackValues($Domains, [string]$Revision) {
    # La version du Secret externe declenche le remplacement du pod Grafana si besoin.
    '--values', '/monitoring/kps-values.yaml',
    '--set-string', "grafana.podAnnotations.lol-watch-revision=$Revision",
    '--set-string', "grafana.grafana\.ini.server.domain=$($Domains.GRAFANA_DOMAIN)",
    '--set-string', "prometheus.prometheusSpec.externalUrl=https://$($Domains.PROMETHEUS_DOMAIN)"
}

function Test-MonitoringChange([string]$Release, [string[]]$Values) {
    # Sans valeurs par defaut, le petit chart local convertit exactement les options
    # de l'upgrade en JSON. Les deux sorties de Helm ont leurs cles triees.
    try {
        $actual = Invoke-MonitoringHelm get values $Release -n obs -o json 2>$null | Out-String
        $expected = Invoke-MonitoringHelm template $Release /monitoring/check-values @Values 2>$null |
            Where-Object { $_ -match '^\s*\{' }
        if ($actual -notmatch '^\s*\{' -or $expected -isnot [string]) { throw 'Valeurs absentes.' }
        $current = $actual | ConvertFrom-Json | ConvertTo-Json -Depth 100 -Compress
        $desired = $expected | ConvertFrom-Json | ConvertTo-Json -Depth 100 -Compress
        return $current -cne $desired
    }
    catch { throw "Comparaison des valeurs Helm impossible. Verifier la release $Release dans obs et ses fichiers de valeurs." }
}

# Ne pas prendre possession d'un namespace partage, ni le supprimer par erreur.
$owner = & $kubectl get namespace obs --ignore-not-found -o 'jsonpath={.metadata.name}/{.metadata.labels.lol-watch-monitoring}'
if ($LASTEXITCODE -ne 0) { throw 'Lecture du namespace obs impossible. Verifier le kubeconfig.' }
if ($owner -and $owner -cne 'obs/true') {
    throw 'Le namespace obs existe deja et ne porte pas le label lol-watch-monitoring=true.'
}
if ($UpdateExisting -and -not $owner) {
    Write-Host 'Supervision absente, aucune installation pendant la mise a jour.'
    return
}

if ($Uninstall) {
    # Fermer les acces web meme apres une installation partielle ou si Helm echoue ensuite.
    $removed = & $kubectl delete secret prometheus-auth -n lol --ignore-not-found -o name
    if ($LASTEXITCODE -ne 0) { throw 'Retrait du Secret lol/prometheus-auth impossible.' }
    # En cas de reprise, le Secret peut avoir disparu avant le redemarrage.
    if ($removed -or $owner) {
        $caddy = & $kubectl get daemonset caddy -n lol --ignore-not-found -o name
        if ($LASTEXITCODE -ne 0) { throw 'Verification du DaemonSet Caddy impossible.' }
        if ($caddy) { Restart-MonitoringCaddy }
    }
    if ($owner) {
        Invoke-MonitoringHelm uninstall adapt mon -n obs --ignore-not-found --wait --timeout 10m

        # Helm 3 conserve les CRD car les supprimer efface leurs objets dans TOUS les namespaces.
        # Ne retirer que celles ajoutees par mon, apres verification de leur contenu.
        $owned = @(Get-MonitoringCrd -l lol-watch-monitoring=true)
        if ($owned.Count) {
            $types = @($owned | ForEach-Object { $_.Split('/')[1] })
            $objects = @{ 'podmonitors.monitoring.coreos.com' = 'mediamtx'; 'prometheusrules.monitoring.coreos.com' = 'debit' }
            foreach ($type in $objects.Keys) {
                if ($type -notin $types) { continue }
                & $kubectl delete $type -n lol -l release=mon "--field-selector=metadata.name=$($objects[$type])" --ignore-not-found
                if ($LASTEXITCODE -ne 0) { throw "Retrait de $type dans lol impossible." }
            }
            $remaining = & $kubectl get ($types -join ',') --all-namespaces -o name
            if ($LASTEXITCODE -ne 0 -or $remaining) {
                throw 'CRD conservees. Verifier les objets de supervision encore presents avant de relancer -Uninstall.'
            }
            & $kubectl delete @owned --ignore-not-found --timeout=3m
            if ($LASTEXITCODE -ne 0) { throw 'Suppression des CRD de supervision inachevee.' }
        }
        & $kubectl delete namespace obs --ignore-not-found --timeout=5m
        if ($LASTEXITCODE -ne 0) { throw 'Suppression du namespace obs inachevee.' }
        & (Get-WatchTool Docker) volume rm lol-watch-helm-cache lol-watch-helm-config
        if ($LASTEXITCODE -ne 0) { throw 'Supervision retiree du cluster, mais volumes Helm locaux encore presents.' }
    }
    Write-Host 'Supervision retiree du cluster.'
    return
}

$json = [System.IO.File]::ReadAllText($dashboard)
if (($json | ConvertFrom-Json).uid -ne 'lol-watch') { throw 'Tableau de bord lol-watch invalide.' }
$domains = Get-WatchDomains
$monChart = @('mon', 'prometheus-community/kube-prometheus-stack', '--version', '96.2.1')
$adaptChart = @('adapt', 'prometheus-community/prometheus-adapter', '--version', '5.4.4')
$adaptValues = @('--values', '/monitoring/adapter-values.yaml')
$upgradeOptions = @('--namespace', 'obs', '--wait', '--timeout', '10m', '--hide-notes')
$repo = @('repo', 'add', 'prometheus-community', 'https://prometheus-community.github.io/helm-charts', '--force-update')

if ($UpdateExisting) {
    # Le chart utilise grafana.admin.existingSecret. Ne lire ni le mot de passe ni le bcrypt.
    $revision = & $kubectl get secret grafana-admin -n obs --request-timeout=20s -o 'jsonpath={.metadata.resourceVersion}'
    if ($LASTEXITCODE -ne 0 -or $revision -isnot [string] -or $revision -cnotmatch '\A[0-9]+\z') {
        throw 'Lecture de la version de grafana-admin impossible.'
    }
    $monValues = Get-MonitoringStackValues $domains $revision
    $previousEncoding = [Console]::OutputEncoding
    try {
        # Windows PowerShell decode la sortie de Docker avec la page de codes de la console.
        [Console]::OutputEncoding = $OutputEncoding
        $changeMon = Test-MonitoringChange mon $monValues
        $changeAdapt = Test-MonitoringChange adapt $adaptValues
        $raw = & $kubectl get configmap dashboard-lol-watch -n obs --ignore-not-found --request-timeout=20s -o json
        if ($LASTEXITCODE -ne 0) { throw 'Lecture du tableau de bord Grafana impossible.' }
        $current = if ($raw) { ($raw | Out-String | ConvertFrom-Json).data.'dashboard-lol-watch.json' }
    }
    finally { [Console]::OutputEncoding = $previousEncoding }

    if ($current -cne $json) { Set-MonitoringDashboard $json }
    if (-not ($changeMon -or $changeAdapt)) {
        Write-Host 'Valeurs Helm inchangees pour mon et adapt.'
        return
    }
    Invoke-MonitoringHelm @repo
    if ($changeMon) { Invoke-MonitoringHelm upgrade @monChart @monValues @upgradeOptions }
    if ($changeAdapt) { Invoke-MonitoringHelm upgrade @adaptChart @adaptValues @upgradeOptions }
    return
}

$password = Read-WatchGrafanaPassword
$bytes = $null
try {
    # Sous Windows, PowerShell termine la ligne par CRLF et Caddy retire uniquement LF.
    # L'entree masquee refuse deja CR et LF dans le mot de passe.
    try {
        $hash = & {
            # PowerShell 5.1 traite aussi la progression du premier telechargement comme stderr.
            $ErrorActionPreference = 'Continue'
            $password | & (Get-WatchTool Docker) run --rm --cpus 1 --network none -i --entrypoint /bin/sh `
                caddy:2.11.7 -ec "tr -d '\r' | caddy hash-password --algorithm bcrypt" 2>$null
            if ($LASTEXITCODE -ne 0) { throw 'Echec de Caddy.' }
        }
    }
    catch { throw 'Calcul du hachage bcrypt impossible.' }
    if ($hash -isnot [string] -or $hash -cnotmatch '\A\$2[aby]\$\d{2}\$[./A-Za-z0-9]{53}\z') {
        throw 'Hachage bcrypt absent ou invalide.'
    }
    if (-not $owner) {
        @'
apiVersion: v1
kind: Namespace
metadata:
  name: obs
  labels:
    lol-watch-monitoring: "true"
'@ | & $kubectl create -f -
        if ($LASTEXITCODE -ne 0) { throw 'Creation du namespace obs refusee.' }
    }

    # Base64 permet les guillemets, accents et autres caracteres sans interpolation YAML.
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($password)
    $setup = @"
apiVersion: v1
kind: Secret
metadata:
  name: grafana-admin
  namespace: obs
type: Opaque
data:
  admin-user: "$([Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes('admin')))"
  admin-password: "$([Convert]::ToBase64String($bytes))"
"@
    # Ne recuperer que le numero de version Kubernetes, sans les donnees du Secret.
    try { $revision = $setup | & $kubectl apply --server-side --field-manager=lol-watch -f - -o 'jsonpath={.metadata.resourceVersion}' 2>$null }
    catch { throw 'Application du Secret grafana-admin impossible.' }
    if ($LASTEXITCODE -ne 0 -or -not $revision) { throw 'Application du Secret grafana-admin impossible.' }

    $hashData = @{ hash = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($hash)) }
    $setup = @"
apiVersion: v1
kind: Secret
metadata:
  name: prometheus-auth
  namespace: lol
type: Opaque
data:
  hash: "$($hashData.hash)"
"@
    try { $setup | & $kubectl apply --server-side --field-manager=lol-watch -f - 2>$null | Out-Null }
    catch { throw 'Application du Secret lol/prometheus-auth impossible.' }
    if ($LASTEXITCODE -ne 0) { throw 'Application du Secret lol/prometheus-auth impossible.' }
}
finally {
    $password = $hash = $null
    if ($bytes) { [Array]::Clear($bytes, 0, $bytes.Length) }
    $setup = $bytes = $null
}

Set-MonitoringDashboard $json
Invoke-MonitoringHelm @repo
$before = @(Get-MonitoringCrd)
try {
    $monValues = Get-MonitoringStackValues $domains $revision
    Invoke-MonitoringHelm upgrade --install @monChart @monValues @upgradeOptions
}
finally {
    # Helm peut avoir installe les CRD meme si un pod n'est pas pret avant le timeout.
    $created = @(Get-MonitoringCrd | Where-Object { $_ -notin $before })
    if ($created.Count) {
        & $kubectl label @created lol-watch-monitoring=true
        if ($LASTEXITCODE -ne 0) { throw 'Marquage des nouvelles CRD impossible. Verifier avant la suppression.' }
    }
}
if (-not $DeferCaddyRestart) { Restart-MonitoringCaddy }
Invoke-MonitoringHelm upgrade --install @adaptChart @adaptValues @upgradeOptions

if (-not $DeferCaddyRestart) { Show-WatchMonitoring $domains }
