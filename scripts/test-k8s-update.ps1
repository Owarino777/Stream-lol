# Tests PowerShell uniquement. Sans outils de déploiement, state ni kubeconfig.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\k8s-components.ps1"
$root = Split-Path -Parent $PSScriptRoot
$settings = @{
    APP_DOMAIN = 'app-192.0.2.10.sslip.io'; PUBLIC_IP = '192.0.2.10'
    RELAY_URL_TEMPLATE = 'https://video-{ip}.sslip.io'; MAX_ACTIVE_SESSIONS = '6'
    TEST_STREAM_ONLY = 'false'; LOAD_TEST_ROUTE = 'false'
    GRAFANA_DOMAIN = 'grafana-192.0.2.10.sslip.io'; PROMETHEUS_DOMAIN = 'prometheus-192.0.2.10.sslip.io'
}
$keys = @{}
foreach ($key in 'ADMIN_TOKEN','AGENT_TOKEN','MEDIAMTX_PUBLISH_TOKEN','DATABASE_URL','RIOT_API_KEY') {
    $keys[$key] = ConvertTo-WatchBase64 "private-test-value-$key"
}
$guestData = @{ GUEST_AGENT_TOKEN = ConvertTo-WatchBase64 'private-guest-token'; GUEST_AGENT_EXPIRES_AT = ConvertTo-WatchBase64 'private-expiry' }
$promData = @{ hash = ConvertTo-WatchBase64 'private-prometheus-hash' }
$dependencies = @{
    api = 'RELAY_URL_TEMPLATE','MAX_ACTIVE_SESSIONS','LOAD_TEST_ROUTE','TEST_STREAM_ONLY'
    mediamtx = 'APP_DOMAIN','RELAY_URL_TEMPLATE'
    caddy = 'RELAY_URL_TEMPLATE','PUBLIC_IP','APP_DOMAIN','GRAFANA_DOMAIN','PROMETHEUS_DOMAIN'
}
foreach ($name in 'api','mediamtx','caddy') {
    $yaml = [IO.File]::ReadAllText("$root\k8s\$name.yaml").Replace('image: IMAGE','image: example:v1')
    $component = New-WatchComponent $name $yaml $settings $keys $guestData $promData
    if ($component.Hash -cnotmatch '^[a-f0-9]{64}$' -or
        -not $component.Manifest.Contains('lol-watch/config-hash: "' + $component.Hash + '"') -or
        $component.Hash -cne (New-WatchComponent $name $yaml $settings $keys $guestData $promData).Hash) {
        throw "Empreinte instable ou absente pour $name."
    }
    foreach ($field in $settings.Keys) {
        $copy = $settings.Clone()
        $copy[$field] += '-changed'
        $other = New-WatchComponent $name $yaml $copy $keys $guestData $promData
        if (($other.Hash -cne $component.Hash) -ne ($field -in $dependencies[$name])) {
            throw "Dépendance incorrecte pour $name et $field."
        }
    }
    foreach ($data in $keys,$guestData,$promData) {
        foreach ($field in @($data.Keys)) {
            $saved = $data[$field]
            if ($component.Manifest.Contains($saved) -or $component.Manifest.Contains((ConvertFrom-WatchBase64 $saved)) -or
                $component.Manifest.Contains((Get-WatchDigest $saved))) { throw "Valeur confidentielle présente dans $name." }
            $data[$field] = ConvertTo-WatchBase64 'private-test-change'
            $other = New-WatchComponent $name $yaml $settings $keys $guestData $promData
            $data[$field] = $saved
            $expected = if ($field -eq 'hash') { 'caddy' } else { 'api' }
            if (($other.Hash -cne $component.Hash) -ne ($name -eq $expected)) { throw "Secret mal attribué à $name ($field)." }
        }
    }
    $newImage = $yaml -replace '(?m)^          image: \S+', '          image: example:v2'
    if ($component.Hash -ceq (New-WatchComponent $name $newImage $settings $keys $guestData $promData).Hash) {
        throw "Image ignorée pour $name."
    }
    if ($name -ne 'api') {
        $file = $yaml.Replace('    ORIGINE_RELAIS {','    example.com {').Replace('    logLevel: info','    logLevel: warn')
        if ($component.Hash -ceq (New-WatchComponent $name $file $settings $keys $guestData $promData).Hash) {
            throw "Configuration montée ignorée pour $name."
        }
    }
}
$configure = [IO.File]::ReadAllText("$PSScriptRoot\configure-k8s.ps1")
if ($configure -match 'rollout\s+restart') { throw 'Redémarrage forcé dans configure-k8s.ps1.' }
$api = [IO.File]::ReadAllText("$root\k8s\api.yaml")
if ($api -notmatch 'type: RollingUpdate\s+rollingUpdate:\s+maxUnavailable: 0\s+maxSurge: 1' -or
    $api -notmatch 'readinessProbe:\s+httpGet: \{path: /health, port: http\}') { throw 'Disponibilité API non garantie.' }
Write-Host '[OK] Empreintes, dépendances, images, fichiers montés, absence de secrets et stratégie API.'

function Test-WatchUpdate([hashtable]$Options, [int]$ExitCode, [string[]]$Expected, [string]$Forbidden) {
    $log = & "$PSScriptRoot\mettre-a-jour.ps1" -Simulation @Options 6>&1 3>&1 | Out-String -Width 4096
    if ($LASTEXITCODE -ne $ExitCode) { throw "Code de sortie inattendu ($($Options.Keys -join ', '))." }
    foreach ($line in $Expected) {
        if (-not $log.Contains($line)) { throw "Sortie attendue absente ($line)." }
    }
    if ($log -match 'terraform|masqué|Copie protégée|rollout restart|kubectl (scale|delete)|LOLWATCH2-|simulated-|[a-f0-9]{64}|00000000-0000-0000-0000-000000000017' -or
        ($Forbidden -and $log -match $Forbidden)) { throw "Action ou sortie interdite ($($Options.Keys -join ', '))." }
}
$unchanged = 'Aucun redémarrage nécessaire'
$none = 'rollout status|helm upgrade'
$blocked = 'docker (build|push|login)|kubectl apply|helm upgrade|rollout status'
Test-WatchUpdate @{} 0 @($unchanged,'HPA api appliqué','HPA mediamtx appliqué','--password-stdin','docker build','docker push','/health','Streaming') $none
Test-WatchUpdate @{ SansAnnotationSimulation = $true } 0 @($unchanged,'--dry-run=server') $none
Test-WatchUpdate @{ SansAnnotationSimulation = $true; MediaMTXModifieSimulation = $true } 1 @('--dry-run=server','-AccepterCoupure') 'docker (build|push|login)|kubectl apply (?!.*--dry-run=server)'
Test-WatchUpdate @{ SansHpaSimulation = $true } 0 @($unchanged,'HPA vidéo : False') "$none|HPA (api|mediamtx) appliqué"
Test-WatchUpdate @{ ApiModifieeSimulation = $true } 0 @('Composants redéployés : api','rollout status deployment/api') 'helm upgrade|rollout status (daemonset|deployment/mediamtx)'
Test-WatchUpdate @{ CaddyModifieSimulation = $true } 0 @('Composants redéployés : caddy','8189','rollout status daemonset/caddy') 'helm upgrade|rollout status deployment'
Test-WatchUpdate @{ ApiModifieeSimulation = $true; CaddyModifieSimulation = $true } 0 @('Composants redéployés : api, caddy','rollout status daemonset/caddy','rollout status deployment/api') 'rollout status deployment/mediamtx'
Test-WatchUpdate @{ SupervisionModifieeSimulation = $true } 0 @($unchanged,'helm upgrade mon') 'rollout status|helm upgrade adapt|--install'
Test-WatchUpdate @{ MediaMTXModifieSimulation = $true } 1 @('Starting','Streaming','Stopping','-AccepterCoupure') $blocked
Test-WatchUpdate @{ MediaMTXModifieSimulation = $true; AccepterCoupure = $true } 0 @('rollout status deployment/mediamtx','/health') 'rollout status (daemonset|deployment/api)'
Test-WatchUpdate @{ MediaMTXModifieSimulation = $true; SansDiffusionSimulation = $true } 0 @('Diffusions en cours : 0','rollout status deployment/mediamtx') 'helm upgrade'
Test-WatchUpdate @{ MediaMTXModifieSimulation = $true; DiffusionPendantBuildSimulation = $true } 1 @('docker push','-AccepterCoupure') 'kubectl apply|helm upgrade'
Test-WatchUpdate @{ EchecSessionsSimulation = $true; AccepterCoupure = $true } 1 @('Impossible de vérifier les sessions') $blocked

$existing = & "$PSScriptRoot\demarrer-seance.ps1" -Simulation -ClusterPresentSimulation 6>&1 | Out-String -Width 4096
if ($LASTEXITCODE -ne 0 -or $existing -notmatch 'Le cluster tourne déjà' -or $existing -notmatch 'Mise à jour terminée' -or
    $existing -match 'terraform (init|plan|apply)|masqué|Copie protégée') { throw 'Bascule vers la mise à jour incorrecte.' }
$declined = & "$PSScriptRoot\demarrer-seance.ps1" -Simulation -ClusterPresentSimulation -MiseAJourSimulation N -ReponseSimulation N 6>&1 3>&1 | Out-String -Width 4096
if ($LASTEXITCODE -ne 0 -or $declined -notmatch '(?s)coupera les diffusions.*renouvellera le code invité.*Création annulée') {
    throw 'Avertissement absent après refus de mise à jour.'
}
Write-Host '[OK] Mise à jour, première migration, HPA, Helm, refus, accord, nouvelle diffusion pendant le build et cluster existant.'
