<#
Configures the Kapsule cluster created by infra-kapsule (PDF infra 3, pages 20 to 26) and deploys k8s\*.yaml.

- Counts workers for MediaMTX and selects the site IP. Each worker builds its own video URL at startup.
- Asks in masked prompts: Riot key, the three application tokens, the PostgreSQL password and the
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
    [switch]$WithLoadTest
)
$ErrorActionPreference = 'Stop'
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$scripts = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = Split-Path -Parent $scripts
$kubectl = Join-Path $scripts 'kubectl.ps1'

$parsed = $null
if (-not [System.Net.IPAddress]::TryParse($DatabaseHost, [ref]$parsed) -or $parsed.AddressFamily -ne 'InterNetwork') {
    throw 'DatabaseHost : indiquer l adresse IPv4 privee donnee par la sortie Terraform db_host.'
}
if ($Image -notmatch '^rg\.[a-z]{2}-[a-z]{3}\.scw\.cloud/[a-z0-9-]+/[a-z0-9-]+:[A-Za-z0-9._-]+$' -or $Image.EndsWith(':latest')) {
    throw 'Image : rg.REGION.scw.cloud/NAMESPACE/NOM:TAG avec un tag fixe (pas latest).'
}
$registry = $Image.Split('/')[0]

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
$appDomain = "app.$publicIp.sslip.io"
$mediaDomain = "video.$publicIp.sslip.io"
Write-Host "Site : https://$appDomain ; relais video : $($workers.Count)"

# 2. Secrets, masked prompts.
function Read-Secret([string]$Label, [string]$Pattern, [string]$Rule) {
    $secure = Read-Host "$Label (saisie masquee)" -AsSecureString
    try {
        $value = [System.Net.NetworkCredential]::new('', $secure).Password
        if ($value -notmatch $Pattern) { throw "$Label : $Rule" }
        return $value
    }
    finally { $secure.Dispose() }
}
$token = '^[A-Za-z0-9_-]{16,256}$'
$tokenRule = '16 a 256 lettres, chiffres, - ou _.'
$riot = Read-Secret 'RIOT_API_KEY' '^[A-Za-z0-9_-]{16,256}$' $tokenRule
$admin = Read-Secret 'ADMIN_TOKEN' $token $tokenRule
$agent = Read-Secret 'AGENT_TOKEN' $token $tokenRule
$publish = Read-Secret 'MEDIAMTX_PUBLISH_TOKEN' $token $tokenRule
if (@($admin, $agent, $publish | Select-Object -Unique).Count -ne 3) {
    throw 'ADMIN_TOKEN, AGENT_TOKEN et MEDIAMTX_PUBLISH_TOKEN doivent etre differents.'
}
$dbPassword = Read-Secret 'Mot de passe PostgreSQL' '^[A-Za-z0-9_-]{16,128}$' 'le meme que pour terraform-scaleway.ps1 -Module kapsule.'
$scwSecret = Read-Secret 'Secret key Scaleway (lecture du registre)' '^[A-Za-z0-9-]{36}$' 'secret key Scaleway (36 caracteres).'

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
  MEDIAMTX_PUBLIC_URL: 'https://$mediaDomain'
  RELAY_URL_TEMPLATE: 'https://video.{ip}.sslip.io'
  SESSIONS_FILE: /app/data/sessions.json
  LOAD_TEST_ROUTE: '$(if ($WithLoadTest) { 'true' } else { 'false' })'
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
    $setup | & $kubectl apply --server-side --field-manager=lol-watch -f -
    if ($LASTEXITCODE -ne 0) { throw 'Creation du namespace, de la configuration ou des secrets refusee.' }
}
finally {
    $setup = $null
    [GC]::Collect()
}

# 3. Manifests (pages 21 to 26). The HPA needs Metrics Server: only with -WithAutoscaling.
$files = @('rbac.yaml', 'api.yaml', 'mediamtx.yaml', 'caddy.yaml')
if ($WithAutoscaling) { $files += 'hpa-api.yaml' }
foreach ($file in $files) {
    $manifest = [System.IO.File]::ReadAllText((Join-Path $root "k8s\$file")).Replace('image: IMAGE', "image: $Image")
    if ($file -eq 'mediamtx.yaml') {
        $manifest = $manifest.Replace('replicas: 1', "replicas: $($workers.Count)")
    }
    $manifest | & $kubectl apply --server-side --field-manager=lol-watch -n lol -f -
    if ($LASTEXITCODE -ne 0) { throw "Application de k8s\$file refusee." }
}
& $kubectl rollout restart deployment/api deployment/mediamtx daemonset/caddy -n lol | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Redemarrage des pods refuse.' }
Write-Host "Deploiement lance. Suivi : .\scripts\kubectl.ps1 get pods -n lol -o wide"
Write-Host "Site : https://$appDomain (certificat emis par Caddy a la premiere connexion)"
