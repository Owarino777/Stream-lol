# Installation ou retrait de la supervision du TP Kapsule.
param([switch]$Uninstall, [switch]$DeferCaddyRestart)
$ErrorActionPreference = 'Stop'
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$scripts = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
. "$scripts\seance-tools.ps1"
$kubectl = Get-WatchTool kubectl
$helm = Get-WatchTool helm
$dashboard = Join-Path (Split-Path -Parent $scripts) 'k8s\monitoring\dashboard-lol-watch.json'

function Invoke-MonitoringHelm {
    & $helm @args
    if ($LASTEXITCODE -ne 0) { throw "Echec de Helm ($($args[0])). Consulter le message ci-dessus." }
}

function Restart-MonitoringCaddy {
    # Kubernetes ne met pas a jour les variables d'environnement des pods en cours.
    & $kubectl rollout restart daemonset/caddy -n lol | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Redemarrage de Caddy refuse apres modification du Secret prometheus-auth.' }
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

# Ne pas prendre possession d'un namespace partage, ni le supprimer par erreur.
$owner = & $kubectl get namespace obs --ignore-not-found -o 'jsonpath={.metadata.name}/{.metadata.labels.lol-watch-monitoring}'
if ($LASTEXITCODE -ne 0) { throw 'Lecture du namespace obs impossible. Verifier le kubeconfig.' }
if ($owner -and $owner -cne 'obs/true') {
    throw 'Le namespace obs existe deja et ne porte pas le label lol-watch-monitoring=true.'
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

    $setup = @"
apiVersion: v1
kind: Secret
metadata:
  name: prometheus-auth
  namespace: lol
type: Opaque
data:
  hash: "$([Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($hash)))"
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

# Fournir le JSON tel quel au sidecar, y compris les legendes Grafana entre doubles accolades.
@{
    apiVersion = 'v1'
    kind = 'ConfigMap'
    metadata = @{ name = 'dashboard-lol-watch'; namespace = 'obs'; labels = @{ grafana_dashboard = '1' } }
    data = @{ 'dashboard-lol-watch.json' = $json }
} | ConvertTo-Json -Depth 5 -Compress | & $kubectl apply --server-side --field-manager=lol-watch -f -
if ($LASTEXITCODE -ne 0) { throw 'Application du tableau de bord Grafana impossible.' }

Invoke-MonitoringHelm repo add prometheus-community https://prometheus-community.github.io/helm-charts --force-update
$before = @(Get-MonitoringCrd)
try {
    # La version du Secret externe declenche le remplacement du pod Grafana si besoin.
    Invoke-MonitoringHelm upgrade --install mon prometheus-community/kube-prometheus-stack --version 96.2.1 `
        --namespace obs --values /monitoring/kps-values.yaml --wait --timeout 10m --hide-notes `
        --set-string "grafana.podAnnotations.lol-watch-revision=$revision" `
        --set-string "grafana.grafana\.ini.server.domain=$($domains.GRAFANA_DOMAIN)" `
        --set-string "prometheus.prometheusSpec.externalUrl=https://$($domains.PROMETHEUS_DOMAIN)"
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
Invoke-MonitoringHelm upgrade --install adapt prometheus-community/prometheus-adapter --version 5.4.4 `
    --namespace obs --values /monitoring/adapter-values.yaml --wait --timeout 10m --hide-notes

if (-not $DeferCaddyRestart) { Show-WatchMonitoring $domains }
