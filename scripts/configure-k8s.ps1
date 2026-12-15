<#
Configuration initiale ou manuelle par -DatabaseHost. Sur un déploiement existant, mettre-a-jour.ps1
réutilise les données déployées et publie l'image uniquement après les contrôles.
Les Secrets passent par stdin en base64, sans copie dans les annotations.
#>
[CmdletBinding(DefaultParameterSetName='Configure')]
param(
    [Parameter(Mandatory, ParameterSetName='Configure')][string]$DatabaseHost,
    [Parameter(ParameterSetName='Configure')][int]$DatabasePort = 5432,
    [Parameter(ParameterSetName='Configure')][string]$Image = 'rg.fr-par.scw.cloud/lol-roman-malik/lol-watch-web:tp1',
    [Parameter(ParameterSetName='Configure')][switch]$WithAutoscaling,
    [Parameter(ParameterSetName='Configure')][switch]$WithLoadTest,
    [Parameter(ParameterSetName='Configure')][switch]$WithVideoAutoscaling,
    [Parameter(ParameterSetName='Configure')][switch]$TestStreamOnly,
    [Parameter(ParameterSetName='Configure')][hashtable]$ApiContext,
    [Parameter(ParameterSetName='Configure')][ValidateRange(1,50)][int]$MaxSessions = 6,
    [Parameter(Mandatory, ParameterSetName='Update')][string]$ImageTag,
    [Parameter(Mandatory, ParameterSetName='Update')][scriptblock]$BeforeApply,
    [ValidatePattern('\A(?-i:[a-z0-9]{1,8})\z')][string]$Domaine,
    [switch]$AccepterCoupure
)
$ErrorActionPreference = 'Stop'
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
. "$PSScriptRoot/deploiement-tools.ps1"
. "$PSScriptRoot/k8s-components.ps1"
$root = Split-Path -Parent $PSScriptRoot
$kubectl = Get-WatchTool kubectl
$update = $PSCmdlet.ParameterSetName -eq 'Update'

# État avant toute écriture, y compris pour contrôler une reconfiguration manuelle
# avec l'ancien jeton et le domaine actuellement en service.
$live = @{
    api = Get-WatchResource deployment/api
    mediamtx = Get-WatchResource deployment/mediamtx
    caddy = Get-WatchResource daemonset/caddy
}
$configMap = Get-WatchResource configmap/lol-config
$appSecret = Get-WatchResource secret/lol-secrets
$pullSecret = Get-WatchResource secret/scw-registry
$guest = (Get-WatchResource secret/lol-guest).data
$prometheus = (Get-WatchResource secret/prometheus-auth).data
$hpas = Get-WatchResource hpa
if ($null -eq $hpas.items) { throw 'Lecture des HPA impossible.' }
$videoHpa = $false
$apiHpa = $false
foreach ($hpa in $hpas.items) {
    $target = $hpa.spec.scaleTargetRef
    if ($hpa.metadata.name -eq 'api' -or ($target.kind -eq 'Deployment' -and $target.name -eq 'api')) {
        if ($hpa.metadata.name -ne 'api' -or $target.kind -ne 'Deployment' -or $target.name -ne 'api') {
            throw 'Un autre HPA entre en conflit avec le pilotage de l''API.'
        }
        $apiHpa = $true
    }
    $targetsRelay = $target.kind -eq 'Deployment' -and $target.name -eq 'mediamtx'
    if ($hpa.metadata.name -ne 'mediamtx' -and -not $targetsRelay) { continue }
    if ($hpa.metadata.name -ne 'mediamtx' -or -not $targetsRelay -or $hpa.metadata.labels.'app.kubernetes.io/managed-by' -ne 'lol-watch') {
        throw "Le HPA $($hpa.metadata.name) existe déjà et entre en conflit avec le pilotage des relais."
    }
    $videoHpa = $true
}

if ($update) {
    if (-not ($live.api -and $live.mediamtx -and $live.caddy)) { throw 'Déploiement incomplet dans lol.' }
    # Garder l'ancienne origine pour les deux contrôles des diffusions avant application.
    if (-not $configMap.data) { throw 'Configuration du déploiement absente dans lol-config.' }
    $config = $configMap.data.PSObject.Copy()
    Assert-WatchDomains $config
    if ($Domaine) { $config.APP_DOMAIN = "app$Domaine-$($config.PUBLIC_IP).sslip.io" }
    if ($config.TEST_STREAM_ONLY -cnotin 'true','false' -or $config.LOAD_TEST_ROUTE -cnotin 'true','false' -or
        $config.MAX_ACTIVE_SESSIONS -notmatch '\A([1-9]|[1-4][0-9]|50)\z' -or -not $config.RELAY_URL_TEMPLATE) {
        throw 'Configuration du déploiement incomplète dans lol-config.'
    }
    $secrets = $appSecret.data
    $pull = $pullSecret.data
    if (-not ($secrets.ADMIN_TOKEN -and $secrets.AGENT_TOKEN -and $secrets.MEDIAMTX_PUBLISH_TOKEN -and
        $secrets.DATABASE_URL -and ($config.TEST_STREAM_ONLY -eq 'true' -or $secrets.RIOT_API_KEY))) {
        throw 'Secret lol-secrets incomplet.'
    }
    $deployed = ($live.api.spec.template.spec.containers | Where-Object name -eq 'api').image
    if ($ImageTag -cnotmatch '\As[0-9]{8}-[a-f0-9]{4,64}\z' -or
        $deployed -cnotmatch '\A([^/]+/[^/]+)/lol-watch-web:[a-zA-Z0-9._-]+\z') { throw 'Image du déploiement invalide.' }
    $endpoint = $Matches[1]
    $registry = Get-WatchRegistry $endpoint
    $Image = "$endpoint/lol-watch-web:$ImageTag"
    try {
        $login = (ConvertFrom-WatchBase64 $pull.'.dockerconfigjson' | ConvertFrom-Json).auths.$registry
        if ($login.username -cne 'nologin' -or $login.password -cnotmatch '\A[A-Za-z0-9-]{36}\z') { throw }
        $LoLWatchSecrets.SCW_SECRET_KEY = $login.password
    }
    catch { throw 'Clé du registre absente ou invalide dans lol/scw-registry.' }
    finally { $login = $null }
    $WithAutoscaling = $apiHpa
    $WithVideoAutoscaling = $videoHpa
    Write-Host "HPA API : $apiHpa, HPA vidéo : $videoHpa, mode test : $($config.TEST_STREAM_ONLY)."
}
else {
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
    $appDomain = "app$Domaine-$publicIp.sslip.io"
    if (-not $Domaine -and (Test-WatchAppDomain $configMap.data.APP_DOMAIN $publicIp)) {
        $appDomain = $configMap.data.APP_DOMAIN
    }
    $mediaDomain = "video-$publicIp.sslip.io"
    $grafanaDomain = "grafana-$publicIp.sslip.io"
    $prometheusDomain = "prometheus-$publicIp.sslip.io"
    Write-Host "Site : https://$appDomain ; workers : $($workers.Count)"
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
    $databaseUrl = "Host=$DatabaseHost;Port=$DatabasePort;Database=rdb;Username=lolwatch;Password=$dbPassword;SSL Mode=Require"
    $config = @{
        PUBLIC_IP = $publicIp
        APP_DOMAIN = $appDomain
        MEDIA_DOMAIN = $mediaDomain
        GRAFANA_DOMAIN = $grafanaDomain
        PROMETHEUS_DOMAIN = $prometheusDomain
        MEDIAMTX_PUBLIC_URL = "https://$mediaDomain"
        RELAY_URL_TEMPLATE = 'https://video-{ip}.sslip.io'
        SESSIONS_FILE = '/app/data/sessions.json'
        MAX_ACTIVE_SESSIONS = [string]$MaxSessions
        LOAD_TEST_ROUTE = $WithLoadTest.IsPresent.ToString().ToLowerInvariant()
        TEST_STREAM_ONLY = $TestStreamOnly.IsPresent.ToString().ToLowerInvariant()
    }
    $secrets = @{
        RIOT_API_KEY = ConvertTo-WatchBase64 $riot
        ADMIN_TOKEN = ConvertTo-WatchBase64 $admin
        AGENT_TOKEN = ConvertTo-WatchBase64 $agent
        MEDIAMTX_PUBLISH_TOKEN = ConvertTo-WatchBase64 $publish
        DATABASE_URL = ConvertTo-WatchBase64 $databaseUrl
    }
    $pull = @{ '.dockerconfigjson' = ConvertTo-WatchBase64 $dockerConfig }
    $riot = $admin = $agent = $publish = $dbPassword = $scwSecret = $auth = $dockerConfig = $databaseUrl = $null
}

if ($WithVideoAutoscaling) {
    $crds = @(& $kubectl get crd podmonitors.monitoring.coreos.com prometheusrules.monitoring.coreos.com --ignore-not-found -o name)
    if ($LASTEXITCODE -ne 0) { throw 'Lecture des CRD de supervision impossible. Verifier les droits Kubernetes.' }
    if ($crds.Count -ne 2) { throw "CRD PodMonitor ou PrometheusRule absente, installer d'abord la supervision (scripts\install-monitoring.ps1)." }
}

$manifests = @{}
$changed = @()
$resources = @()
foreach ($name in 'api','mediamtx','caddy') {
    $source = [IO.File]::ReadAllText("$root/k8s/$name.yaml").Replace('image: IMAGE', "image: $Image")
    $component = New-WatchComponent $name $source $config $secrets $guest $prometheus
    if ($name -eq 'api' -and $null -ne $ApiContext) {
        # Le renouvellement invité de fin de démarrage peut réappliquer exactement
        # cette API sans relire d'autres clés ni laisser une empreinte périmée.
        $ApiContext.Source = $source
        $ApiContext.BaseHash = $component.BaseHash
    }
    $previous = $live[$name].spec.template.metadata.annotations.'lol-watch/config-hash'
    $manifests[$name] = $component.Manifest
    if ($previous -ceq $component.Hash -and (Test-WatchImages $component $live[$name])) {
        # Ne pas réconcilier par inadvertance un template modifié hors de ces scripts.
        # Les ConfigMaps et Services restent gérés indépendamment des pods.
        $manifests[$name] = $component.OtherDocuments
        continue
    }
    if ($live[$name] -and -not $previous) {
        $old = New-WatchComponent $name $source $configMap.data $appSecret.data $guest $prometheus
        if ($old.Hash -ceq $component.Hash -and (Test-WatchLegacyComponent $component $live[$name])) {
            # L'API peut recevoir sa stratégie RollingUpdate sans modifier son modèle de pod.
            $manifests[$name] = if ($name -eq 'api') { $component.LegacyManifest } else { $component.OtherDocuments }
            continue
        }
    }
    $changed += $name
    $resources += $component.Resource
}

$manual = $videoHpa -and -not $WithVideoAutoscaling
$interrupt = ($live.mediamtx -and 'mediamtx' -in $changed) -or
    ($manual -and $live.mediamtx.spec.replicas -gt $workers.Count)
if ($changed.Count) { Write-Host "Composants redéployés : $($changed -join ', ')" }
else { Write-Host 'Aucun redémarrage nécessaire' }
if ('caddy' -in $changed -and $live.caddy -and -not $interrupt) {
    Write-Host 'Caddy : les lecteurs déjà connectés continuent en WebRTC direct sur 8189. Seuls les nouveaux chargements de page attendent quelques secondes.'
}
$domainChange = $Domaine -and $configMap -and $configMap.data.APP_DOMAIN -cne $config.APP_DOMAIN
if ($domainChange) {
    Write-Host "Changement du site vers https://$($config.APP_DOMAIN). Les anciens codes invités contiennent l'ancienne adresse."
}
if ($update -or $interrupt) {
    Assert-WatchSessions $configMap.data $appSecret.data $interrupt -AccepterCoupure:$AccepterCoupure -DomainChange:$domainChange
}
if ($update) {
    & $BeforeApply $registry $Image | Out-Host
    # Une diffusion peut avoir débuté pendant la construction de l'image.
    if ($interrupt) { Assert-WatchSessions $configMap.data $appSecret.data $true -AccepterCoupure:$AccepterCoupure -DomainChange:$domainChange }
}

# Ne jamais renvoyer les métadonnées gérées par le serveur. resourceVersion évite
# d'écraser une modification concurrente après la lecture des Secrets.
function Set-WatchData([string]$Name, $Data, $Current, [string]$Type) {
    $object = @{
        apiVersion = 'v1'
        kind = 'ConfigMap'
        metadata = @{ name = $Name; namespace = 'lol' }
        data = $Data
    }
    if ($Type) { $object.kind = 'Secret'; $object.type = $Type }
    if ($Current) { $object.metadata.resourceVersion = $Current.metadata.resourceVersion }
    try {
        $object | ConvertTo-Json -Compress -Depth 6 | & $kubectl apply --server-side --field-manager=lol-watch -f - 2>$null | Out-Null
        if ($LASTEXITCODE -ne 0) { throw }
    }
    catch { throw "Application de lol/$Name refusée. Vérifier les droits et les modifications concurrentes." }
}
if (-not $update) {
    "apiVersion: v1$([char]10)kind: Namespace$([char]10)metadata: {name: lol}" |
        & $kubectl apply --server-side --field-manager=lol-watch -f - | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Création du namespace lol refusée.' }
}
Set-WatchData lol-config $config $configMap
Set-WatchData lol-secrets $secrets $appSecret Opaque
Set-WatchData scw-registry $pull $pullSecret kubernetes.io/dockerconfigjson

$files = @('rbac','api','mediamtx','caddy')
if ($WithAutoscaling) { $files += 'hpa-api' }
if ($WithVideoAutoscaling) { $files += 'podmonitor','debit','hpa-video' }
foreach ($name in $files) {
    $manifest = if ($manifests.ContainsKey($name)) { $manifests[$name] } else { [IO.File]::ReadAllText("$root/k8s/$name.yaml") }
    if (-not $manifest) { continue }
    try {
        $manifest | & $kubectl apply --server-side --field-manager=lol-watch -n lol -f - 2>$null | Out-Null
        if ($LASTEXITCODE -ne 0) { throw }
    }
    catch { throw "Application de k8s/$name.yaml refusée." }
}
if ($manual) {
    & $kubectl delete hpa mediamtx -n lol --wait --timeout=1m
    if ($LASTEXITCODE -ne 0) { throw 'Retrait du HPA vidéo refusé. Nombre de relais inchangé.' }
    & $kubectl scale deployment/mediamtx -n lol "--replicas=$($workers.Count)"
    if ($LASTEXITCODE -ne 0) { throw 'Ajustement du nombre de relais aux workers refusé.' }
}
if ($update) { return $resources }
Write-Host "Suivi dans PowerShell : ./scripts/kubectl.ps1 get pods -n lol -o wide"
Write-Host "Site : https://$appDomain"
