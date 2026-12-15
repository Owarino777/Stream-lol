<#
Configures the Kapsule cluster created by infra-kapsule (PDF infra 3, pages 20 to 39).

- One relay per worker by default. With -WithVideoAutoscaling the HPA controls the relay count.
- Asks in masked prompts: Riot key (unless -TestStreamOnly), three application tokens, PostgreSQL password and
  Scaleway secret key (registry pull). They are sent to the cluster on kubectl's standard input only:
  never in arguments, files, PowerShell history or Git. Kubernetes keeps them in the Secrets of namespace lol,
  deleted with the cluster.
- Applies the manifests with the image name filled in. Server-side apply: no copy of the Secrets in annotations.

  powershell -NoProfile -ExecutionPolicy Bypass -File scripts\configure-k8s.ps1 -DatabaseHost 172.16.x.x
#>
param(
    [Parameter(Mandatory = $true)][string]$DatabaseHost,
    [int]$DatabasePort = 5432,
    [string]$Image = 'rg.fr-par.scw.cloud/lol-roman-malik/lol-watch-web:tp1',
    [switch]$WithAutoscaling,
    # Page 27: enables the bounded /api/public/load route used by k6 (disable it again after the test).
    [switch]$WithLoadTest,
    [switch]$WithVideoAutoscaling,
    [switch]$TestStreamOnly,
    [ValidateRange(1,50)][int]$MaxSessions = 6
)
$ErrorActionPreference = 'Stop'
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$scripts = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = Split-Path -Parent $scripts
. "$scripts\seance-tools.ps1"
$kubectl = Get-WatchTool kubectl

$parsed = $null
if (-not [System.Net.IPAddress]::TryParse($DatabaseHost, [ref]$parsed) -or $parsed.AddressFamily -ne 'InterNetwork') {
    throw 'DatabaseHost : indiquer l adresse IPv4 privee donnee par la sortie Terraform db_host.'
}
if ($Image -notmatch '^rg\.[a-z]{2}-[a-z]{3}\.scw\.cloud/[a-z0-9-]+/[a-z0-9-]+:[A-Za-z0-9._-]+$' -or $Image.EndsWith(':latest')) {
    throw 'Image : rg.REGION.scw.cloud/NAMESPACE/NOM:TAG avec un tag fixe (pas latest).'
}
$registry = $Image.Split('/')[0]

# Check prerequisites before prompting for secrets or modifying the deployment.
if ($WithVideoAutoscaling) {
    $crds = @(& $kubectl get crd podmonitors.monitoring.coreos.com prometheusrules.monitoring.coreos.com --ignore-not-found -o name)
    if ($LASTEXITCODE -ne 0) { throw 'Lecture des CRD de supervision impossible. Verifier les droits Kubernetes.' }
    if ($crds.Count -ne 2) { throw "CRD PodMonitor ou PrometheusRule absente, installer d'abord la supervision (scripts\install-monitoring.ps1)." }
}

# Refuse a competing controller, including an HPA with a different name targeting the same Deployment.
$hpas = (& $kubectl get hpa -n lol -o json | Out-String) | ConvertFrom-Json
if ($LASTEXITCODE -ne 0) { throw 'Lecture des HPA impossible. Verifier le kubeconfig.' }
$videoHpa = $false
foreach ($hpa in $hpas.items) {
    $target = $hpa.spec.scaleTargetRef
    $targetsRelay = $target.kind -eq 'Deployment' -and $target.name -eq 'mediamtx'
    if ($hpa.metadata.name -ne 'mediamtx' -and -not $targetsRelay) { continue }
    if ($hpa.metadata.name -ne 'mediamtx' -or -not $targetsRelay -or $hpa.metadata.labels.'app.kubernetes.io/managed-by' -ne 'lol-watch') {
        throw "Le HPA $($hpa.metadata.name) existe deja et entre en conflit avec le pilotage des relais."
    }
    $videoHpa = $true
}

# 1. Keep the site on the oldest schedulable worker when adding workers to the Kapsule pool.
$nodes = (& $kubectl get nodes -o json | Out-String) | ConvertFrom-Json
if ($LASTEXITCODE -ne 0) { throw 'kubectl get nodes a echoue : verifier le kubeconfig.' }
$workers = @($nodes.items | Where-Object {
    -not $_.spec.unschedulable -and $null -eq $_.metadata.labels.'node-role.kubernetes.io/control-plane'
} | Sort-Object { $_.metadata.creationTimestamp }, { $_.metadata.name })
if ($workers.Count -eq 0) { throw 'Aucun worker disponible dans le pool Kapsule.' }
$workerIps = foreach ($worker in $workers) {
    $ipv4 = $worker.status.addresses | Where-Object {
        $_.type -eq 'ExternalIP' -and [System.Net.IPAddress]::TryParse($_.address, [ref]$parsed) -and
        $parsed.AddressFamily -eq 'InterNetwork' -and $parsed.ToString() -eq $_.address
    } | Select-Object -ExpandProperty address -First 1
    if (-not $ipv4) { throw "Aucune ExternalIP IPv4 sur le worker $($worker.metadata.name)." }
    $ipv4
}
$publicIp = @($workerIps)[0]
# Tiret apres chaque prefixe : Scaleway redonne souvent la meme IP et Let's Encrypt limite a 5 certificats
# par nom et par semaine. La forme app.IP.sslip.io a atteint cette limite le 15 decembre 2026.
$appDomain = "app-$publicIp.sslip.io"
$mediaDomain = "video-$publicIp.sslip.io"
$grafanaDomain = "grafana-$publicIp.sslip.io"
$prometheusDomain = "prometheus-$publicIp.sslip.io"
Write-Host "Site : https://$appDomain ; workers : $($workers.Count)"

# 2. Secrets, masked prompts.
function Read-Secret([string]$Label, [string]$Pattern, [string]$Rule, [string]$Name = $Label) {
    $value = Read-WatchSecret $Name "$Label (saisie masquee)"
    if ($value -notmatch $Pattern) { throw "$Label : $Rule" }
    return $value
}
$token = '^[A-Za-z0-9_-]{16,256}$'
$tokenRule = '16 a 256 lettres, chiffres, - ou _.'
$riot = if ($TestStreamOnly) { '' } else { Read-Secret 'RIOT_API_KEY' $token $tokenRule }
$admin = Read-Secret 'ADMIN_TOKEN' $token $tokenRule
$agent = Read-Secret 'AGENT_TOKEN' $token $tokenRule
$publish = Read-Secret 'MEDIAMTX_PUBLISH_TOKEN' $token $tokenRule
if (@($admin, $agent, $publish | Select-Object -Unique).Count -ne 3) {
    throw 'ADMIN_TOKEN, AGENT_TOKEN et MEDIAMTX_PUBLISH_TOKEN doivent etre differents.'
}
$dbPassword = Read-Secret 'Mot de passe PostgreSQL' '^[A-Za-z0-9_-]{16,128}$' 'le meme que pour terraform-scaleway.ps1 -Module kapsule.' DB_PASSWORD
$scwSecret = Read-Secret 'Secret key Scaleway (lecture du registre)' '^[A-Za-z0-9-]{36}$' 'secret key Scaleway (36 caracteres).' SCW_SECRET_KEY

$auth = [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes("nologin:$scwSecret"))
$dockerConfig = '{"auths":{"' + $registry + '":{"username":"nologin","password":"' + $scwSecret + '","auth":"' + $auth + '"}}}'
$dockerConfig = [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes($dockerConfig))
$databaseUrl = "Host=$DatabaseHost;Port=$DatabasePort;Database=rdb;Username=lolwatch;Password=$dbPassword;SSL Mode=Require"

$setup = @"
apiVersion: v1
kind: Namespace
metadata:
  name: lol
---
apiVersion: v1
kind: ConfigMap
metadata:
  name: lol-config
  namespace: lol
data:
  PUBLIC_IP: '$publicIp'
  APP_DOMAIN: '$appDomain'
  MEDIA_DOMAIN: '$mediaDomain'
  GRAFANA_DOMAIN: '$grafanaDomain'
  PROMETHEUS_DOMAIN: '$prometheusDomain'
  MEDIAMTX_PUBLIC_URL: 'https://$mediaDomain'
  RELAY_URL_TEMPLATE: 'https://video-{ip}.sslip.io'
  SESSIONS_FILE: /app/data/sessions.json
  MAX_ACTIVE_SESSIONS: '$MaxSessions'
  LOAD_TEST_ROUTE: '$(if ($WithLoadTest) { 'true' } else { 'false' })'
  TEST_STREAM_ONLY: '$(if ($TestStreamOnly) { 'true' } else { 'false' })'
---
apiVersion: v1
kind: Secret
metadata:
  name: lol-secrets
  namespace: lol
type: Opaque
stringData:
  RIOT_API_KEY: '$riot'
  ADMIN_TOKEN: '$admin'
  AGENT_TOKEN: '$agent'
  MEDIAMTX_PUBLISH_TOKEN: '$publish'
  DATABASE_URL: '$databaseUrl'
---
apiVersion: v1
kind: Secret
metadata:
  name: scw-registry
  namespace: lol
type: kubernetes.io/dockerconfigjson
data:
  .dockerconfigjson: $dockerConfig
"@
$riot = $admin = $agent = $publish = $dbPassword = $scwSecret = $auth = $dockerConfig = $databaseUrl = $null
try {
    $setup | & $kubectl apply --server-side --field-manager=lol-watch -f - 2>$null
    if ($LASTEXITCODE -ne 0) { throw 'Creation du namespace, de la configuration ou des secrets refusee.' }
}
catch { throw 'Creation du namespace, de la configuration ou des secrets refusee.' }
finally {
    $setup = $null
    [GC]::Collect()
}

# 3. The API HPA uses Metrics Server. The video HPA uses the Prometheus Adapter.
$files = @('rbac.yaml', 'api.yaml', 'mediamtx.yaml', 'caddy.yaml')
if ($WithAutoscaling) { $files += 'hpa-api.yaml' }
if ($WithVideoAutoscaling) { $files += 'podmonitor.yaml', 'debit.yaml', 'hpa-video.yaml' }
foreach ($file in $files) {
    $manifest = [System.IO.File]::ReadAllText((Join-Path $root "k8s\$file")).Replace('image: IMAGE', "image: $Image")
    $manifest | & $kubectl apply --server-side --field-manager=lol-watch -n lol -f -
    if ($LASTEXITCODE -ne 0) { throw "Application de k8s\$file refusee." }
}
if (-not $WithVideoAutoscaling) {
    if ($videoHpa) {
        & $kubectl delete hpa mediamtx -n lol --wait --timeout=1m
        if ($LASTEXITCODE -ne 0) { throw 'Retrait du HPA video refuse. Nombre de relais inchange.' }
    }
    # Keep spec.replicas out of server-side apply so the HPA can take over without a reset.
    & $kubectl scale deployment/mediamtx -n lol "--replicas=$($workers.Count)"
    if ($LASTEXITCODE -ne 0) { throw 'Ajustement du nombre de relais aux workers refuse.' }
}
& $kubectl rollout restart deployment/api deployment/mediamtx daemonset/caddy -n lol | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Redemarrage des pods refuse.' }
Write-Host "Deploiement lance. Suivi : .\scripts\kubectl.ps1 get pods -n lol -o wide"
Write-Host "Site : https://$appDomain (certificat emis par Caddy a la premiere connexion)"
