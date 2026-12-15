# Tests PowerShell uniquement. Sans outils de déploiement, state ni kubeconfig.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/k8s-components.ps1"
$fixture = [ordered]@{ template = 'a''<&>"é'; RELAY_URL_TEMPLATE = 'test' }
if ((Get-WatchTemplateDigest $fixture) -cne 'd35e94587efab9aabcf78eb7ef77fe9ee7768ae1981c37ba1e0d8dc9eb956477') {
    throw 'Empreinte incompatible avec les déploiements Windows PowerShell 5.1.'
}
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
    $yaml = [IO.File]::ReadAllText("$root/k8s/$name.yaml").Replace('image: IMAGE','image: example:v1')
    $component = New-WatchComponent $name $yaml $settings $keys $guestData $promData
    if ($name -eq 'caddy') {
        $storage = [regex]::Match($component.Manifest, '(?ms)^  storage\.py: \|\n(.+?)^  Caddyfile:').Groups[1].Value
        $expectedScript = [IO.File]::ReadAllText("$root/k8s/caddy-storage.py").Replace([string][char]13, '')
        if (($storage -replace '(?m)^    ', '').TrimEnd() -cne $expectedScript.TrimEnd() -or
            $component.Manifest -match 'CADDY_STORAGE_SCRIPT|BEGIN [A-Z ]*PRIVATE KEY|hostPath:|persistentVolumeClaim:' -or
            $component.Manifest -notmatch 'serviceAccountName: caddy\s+automountServiceAccountToken: false' -or
            $component.Manifest -notmatch '(?s)initContainers:.*restartPolicy: Always.*startupProbe:.*test -s /config/worker.*\n      containers:' -or
            [regex]::Matches($component.Manifest, 'name: data, mountPath: /data/caddy').Count -ne 2 -or
            ($component.Manifest -split '(?m)^      containers:')[1] -match 'mountPath: /var/run/secrets') {
            throw 'Stockage non monté, script incorrect ou accès excessif de Caddy.'
        }
        $rbac = [IO.File]::ReadAllText("$root/k8s/rbac.yaml")
        $secret = @($rbac -split '(?m)^---' -match '(?m)^kind: Secret\s')
        if ($secret.Count -ne 1 -or $secret[0] -notmatch 'name: caddy-storage\s+namespace: lol' -or
            $secret[0] -match '(?m)^(data|stringData):' -or
            $rbac -notmatch 'resources: \[secrets\]\s+resourceNames: \[caddy-storage\]\s+verbs: \[get, patch\]' -or
            $rbac -notmatch 'kind: Role\s+name: caddy-storage\s+subjects:\s+- \{kind: ServiceAccount, name: caddy, namespace: lol\}') {
            throw 'Secret Caddy ou droits incorrects.'
        }
    }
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
$configure = [IO.File]::ReadAllText("$PSScriptRoot/configure-k8s.ps1")
if ($configure -match 'rollout\s+restart') { throw 'Redémarrage forcé dans configure-k8s.ps1.' }
$api = [IO.File]::ReadAllText("$root/k8s/api.yaml")
if ($api -notmatch 'type: RollingUpdate\s+rollingUpdate:\s+maxUnavailable: 0\s+maxSurge: 1' -or
    $api -notmatch 'readinessProbe:\s+httpGet: \{path: /health, port: http\}') { throw 'Disponibilité API non garantie.' }
Write-Host '[OK] Empreintes, dépendances, images, fichiers montés, absence de secrets et stratégie API.'

function Test-WatchUpdate([hashtable]$Options, [int]$ExitCode, [string[]]$Expected, [string]$Forbidden) {
    $log = & "$PSScriptRoot/mettre-a-jour.ps1" -Simulation @Options 6>&1 3>&1 | Out-String -Width 4096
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
Test-WatchUpdate @{ Domaine = 'live' } 1 @('mediamtx, caddy','-AccepterCoupure') $blocked
Test-WatchUpdate @{ Domaine = 'live'; SansDiffusionSimulation = $true } 0 @('GET https://app-192.0.2.10.sslip.io/api/admin/sessions','GET https://applive-192.0.2.10.sslip.io/health','access-code.ps1') 'kubectl exec|rollout status deployment/api'
Test-WatchUpdate @{ Domaine = '0'; EchecHttpsSimulation = $true; SansDiffusionSimulation = $true } 0 @('kubectl exec -i','https://app0-192.0.2.10.sslip.io/health') 'rollout status deployment/api'
Test-WatchUpdate @{ Domaine = 'live'; EchecHttpsSimulation = $true; DiffusionPendantBuildSimulation = $true } 1 @('kubectl exec -i','docker push','-AccepterCoupure') 'kubectl apply|helm upgrade'
Test-WatchUpdate @{ Domaine = 'live'; EchecSessionsSimulation = $true; AccepterCoupure = $true } 1 @('Impossible de vérifier les sessions') $blocked

foreach ($invalid in '', 'Test', 'x-y', 'a_b', '123456789', 'a/', "a' b", "a$([char]10)") {
    foreach ($scriptName in 'mettre-a-jour','demarrer-deploiement') {
        $rejected = $false
        try { & "$PSScriptRoot/$scriptName.ps1" -Simulation -Domaine $invalid 6>$null }
        catch [System.Management.Automation.ParameterBindingException] { $rejected = $true }
        if (-not $rejected) { throw "Préfixe invalide accepté par $scriptName." }
    }
}
$start = & "$PSScriptRoot/demarrer-deploiement.ps1" -Simulation -Domaine a2345678 6>&1 | Out-String -Width 4096
if ($LASTEXITCODE -ne 0 -or -not $start.Contains('GET https://appa2345678-192.0.2.10.sslip.io/health') -or
    -not $start.Contains('Transmettre le code invité')) { throw 'Démarrage avec préfixe incorrect.' }
Write-Host '[OK] Préfixe de site, adresse du code invité, ancienne origine et secours local sans ignorer les directs.'

$existing = & "$PSScriptRoot/demarrer-deploiement.ps1" -Simulation -ClusterPresentSimulation 6>&1 | Out-String -Width 4096
if ($LASTEXITCODE -ne 0 -or $existing -notmatch 'Le cluster tourne déjà' -or $existing -notmatch 'Mise à jour terminée' -or
    $existing -match 'terraform (init|plan|apply)|masqué|Copie protégée') { throw 'Bascule vers la mise à jour incorrecte.' }
$declined = & "$PSScriptRoot/demarrer-deploiement.ps1" -Simulation -ClusterPresentSimulation -MiseAJourSimulation N -ReponseSimulation N 6>&1 3>&1 | Out-String -Width 4096
if ($LASTEXITCODE -ne 0 -or $declined -notmatch '(?s)coupera les diffusions.*renouvellera le code invité.*Création annulée') {
    throw 'Avertissement absent après refus de mise à jour.'
}
Write-Host '[OK] Mise à jour, première migration, HPA, Helm, refus, accord, nouvelle diffusion pendant le build et cluster existant.'
