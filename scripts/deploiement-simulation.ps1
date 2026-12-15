# Chargé uniquement dans la portée du lanceur -Simulation. Les vrais sous-scripts
# construisent leurs manifests et transportent leurs entrées standard habituelles.
Write-Host '[Simulation] Aucun appel externe, aucun fichier de déploiement, aucun accès au presse-papiers.'
$simulationData = @{
    prompts = @{}
    objects = @{}
    hpas = @()
    monitoring = $false
    updating = $false
    domains = @{
        PUBLIC_IP = '192.0.2.10'
        APP_DOMAIN = 'app-192.0.2.10.sslip.io'
        GRAFANA_DOMAIN = 'grafana-192.0.2.10.sslip.io'
        PROMETHEUS_DOMAIN = 'prometheus-192.0.2.10.sslip.io'
    }
}

function Initialize-SimulatedDeployment([string]$Tag) {
    . "$PSScriptRoot/k8s-components.ps1"
    $simulationData.updating = $true
    $simulationData.monitoring = $simulationData.hashStored = $true
    $cluster = $simulationData.objects
    $config = $simulationData.domains + @{
        MAX_ACTIVE_SESSIONS = '9'; LOAD_TEST_ROUTE = 'true'; TEST_STREAM_ONLY = 'true'
        RELAY_URL_TEMPLATE = 'https://video-{ip}.sslip.io'
    }
    $simulationData.key = '00000000-0000-0000-0000-000000000017'
    $simulationData.admin = 'simulated-admin-token'
    $auth = @{ auths = @{ 'rg.fr-par.scw.cloud' = @{ username = 'nologin'; password = $simulationData.key } } }
    $app = @{
        ADMIN_TOKEN = ConvertTo-WatchBase64 $simulationData.admin
        AGENT_TOKEN = ConvertTo-WatchBase64 'simulated-agent-token'
        MEDIAMTX_PUBLISH_TOKEN = ConvertTo-WatchBase64 'simulated-publish-token'
        DATABASE_URL = ConvertTo-WatchBase64 'Host=simulation;Password=simulated-database'
        RIOT_API_KEY = ''
    }
    $guest = @{
        GUEST_AGENT_TOKEN = ConvertTo-WatchBase64 'simulated-guest-token'
        GUEST_AGENT_EXPIRES_AT = ConvertTo-WatchBase64 '2026-12-15T17:00:00Z'
    }
    $prom = @{ hash = ConvertTo-WatchBase64 'simulated-prometheus-hash' }
    $cluster['configmap/lol-config'] = @{ data = $config }
    $cluster['secret/lol-secrets'] = @{ data = $app }
    $cluster['secret/lol-guest'] = @{ data = $guest }
    $cluster['secret/prometheus-auth'] = @{ data = $prom }
    $cluster['secret/scw-registry'] = @{ data = @{ '.dockerconfigjson' = ConvertTo-WatchBase64 ($auth | ConvertTo-Json -Depth 4 -Compress) } }
    if ($ApiModifieeSimulation) { $Tag = 'ancienne' }
    $image = "rg.fr-par.scw.cloud/lol-exemple/lol-watch-web:$Tag"
    foreach ($name in 'api','mediamtx','caddy') {
        $source = [IO.File]::ReadAllText("$watchRoot/k8s/$name.yaml").Replace('image: IMAGE', "image: $image").Replace([string][char]13, '')
        if (($name -eq 'mediamtx' -and $MediaMTXModifieSimulation) -or ($name -eq 'caddy' -and $CaddyModifieSimulation)) {
            $source = $source.Replace('ORIGINE_RELAIS', 'ANCIENNE_ORIGINE')
        }
        $component = New-WatchComponent $name $source $config $app $guest $prom
        $images = [regex]::Matches($source, '(?m)^          image: (\S+)')
        $annotations = @{}
        if (-not $SansAnnotationSimulation) { $annotations['lol-watch/config-hash'] = $component.Hash }
        $cluster[$component.Resource] = @{ spec = @{ replicas = 2; template = @{
            metadata = @{ annotations = $annotations }
            spec = @{ containers = @(@{ name = $name; image = $images[$images.Count - 1].Groups[1].Value }) }
        } } }
        if ($name -ne 'api') {
            $cluster["configmap/$name-config"] = @{ metadata = @{ name = "$name-config" }; data = @{ file = ($component.OtherDocuments -split '---')[0] } }
        }
        if (-not $SansHpaSimulation -and $name -ne 'caddy') {
            $simulationData.hpas += @{
                metadata = @{ name = $name; labels = @{ 'app.kubernetes.io/managed-by' = 'lol-watch' } }
                spec = @{ scaleTargetRef = @{ kind = 'Deployment'; name = $name } }
            }
        }
    }
}

function Get-SimulatedSessions($Uri, $Admin) {
    if ($Uri -cne "https://$($simulationData.domains.APP_DOMAIN)/api/admin/sessions" -or $Admin -cne $simulationData.admin) {
        throw 'Lecture des sessions non authentifiée.'
    }
    Write-Host "[Simulation] GET $Uri"
    if ($EchecSessionsSimulation -or $EchecHttpsSimulation) { throw 'Site indisponible.' }
    Get-SimulatedSessionList
}

function Get-SimulatedSessionList {
    if ($SansDiffusionSimulation -or ($DiffusionPendantBuildSimulation -and -not $simulationData.pushed)) {
        return '[{"id":"00000000-0000-0000-0000-000000000001","state":"Queued"}]'
    }
    return '[{"id":"00000000-0000-0000-0000-000000000002","state":"Starting"},{"id":"00000000-0000-0000-0000-000000000003","state":"Streaming"},{"id":"00000000-0000-0000-0000-000000000004","state":"Stopping"}]'
}

function Read-Host([string]$Prompt, [switch]$AsSecureString) {
    if ($simulationData.updating) { throw 'Saisie inattendue en mise à jour.' }
    if ($AsSecureString) {
        if ($simulationData.prompts.ContainsKey($Prompt)) { throw 'Secret demandé deux fois.' }
        $simulationData.prompts[$Prompt] = $true
        Write-Host "[Simulation] $Prompt [masqué]"
        $value = if ($Prompt -like 'Clé secrète*') { [Guid]::NewGuid().ToString() } else { 'Ab9-' + (New-WatchToken) }
        if ($Prompt -like 'Mot de passe Grafana*') { $value += ' é$&"' }
        return ConvertTo-SecureString $value -AsPlainText -Force
    }
    $answer = if ($Prompt -like 'Générer*') { $GenerationSimulation }
        elseif ($Prompt -like 'Le cluster tourne*') { $MiseAJourSimulation }
        elseif ($Prompt -like 'Une fois*') { '' } else { $ReponseSimulation }
    Write-Host "[Simulation] $Prompt $answer"
    return $answer
}

function Show-SimulatedCommand([string]$Name, [string[]]$Arguments) {
    $line = $Arguments -join ' '
    foreach ($secret in $LoLWatchSecrets.Values) {
        if ($line.Contains($secret) -or $line.Contains([Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($secret)))) {
            throw "Secret dans les arguments de $Name."
        }
    }
    if ($line.Contains('LOLWATCH2-')) { throw 'Code en argument.' }
    Write-Host "[Simulation] $Name $line [arguments sans secret]"
    $global:LASTEXITCODE = 0
}

function Invoke-SimulatedDocker {
    $payload = $input -join [char]10
    $index = [Array]::IndexOf($args, 'terraform')
    if ($index -ge 0) {
        # Inspecter aussi les arguments du docker run qui encapsule Terraform.
        foreach ($secret in $LoLWatchSecrets.Values) {
            if (($args -join ' ').Contains($secret)) { throw 'Secret en argument de Docker.' }
        }
        if (($args -join ' ') -match 'SCW_ACCESS_KEY|SCW_SECRET_KEY|TF_VAR_|export ' -or '--interactive' -notin $args) {
            throw 'Transport Terraform hors du canal prévu.'
        }
        $command = $args[($index + 1)..($args.Length - 1)]
        $payload | Invoke-SimulatedTerraform @command
        return
    }
    Show-SimulatedCommand docker $args
    switch ($args[0]) {
        'run' {
            if ($payload -cne $LoLWatchSecrets.GRAFANA_PASSWORD -or '-i' -notin $args -or
                $args[-1] -cne "tr -d '\r' | caddy hash-password --algorithm bcrypt") {
                throw 'Hachage Caddy sans le mot de passe Grafana sur stdin.'
            }
            # Valeur factice de la bonne longueur. Ne jamais afficher le résultat.
            $simulationData.hash = '$2a$14$' + ('.' * 53)
            $simulationData.hash
        }
        'info' { 'linux' }
        'context' { if ([IO.Path]::DirectorySeparatorChar -eq '\') { 'npipe:////./pipe/simulation' } else { 'unix:///simulation.sock' } }
        'login' {
            if ($simulationData.updating -and $payload -cne $simulationData.key) { throw 'Clé différente du Secret de pull.' }
            if ($payload -cne $LoLWatchSecrets.SCW_SECRET_KEY -or '--password-stdin' -notin $args) { throw 'Login sans stdin.' }
        }
        'build' {
            if (($args -join ' ') -cnotmatch '(^| )--platform( |=)linux/amd64( |$)') {
                throw 'Plateforme de construction incompatible avec les workers.'
            }
        }
        'push' {
            $simulationData.pushed = $true
            Write-Host '[Simulation] Clé du registre transmise en mémoire.'
        }
    }
}

function Invoke-SimulatedTerraform {
    Show-SimulatedCommand terraform $args
    if ('-destroy' -in $args -and -not $ClusterAbsentSimulation -and -not $simulationData.hashRemoved) {
        throw 'Secret prometheus-auth non retiré avant le plan de suppression.'
    }
    if ($args[0] -in 'plan','apply') {
        $lines = ($input -join '') -split '\n'
        if ('-var-file=/dev/stdin' -notin $args -or
            $lines[0] -cne ('scw_access_key = "{0}"' -f $LoLWatchSecrets.SCW_ACCESS_KEY) -or
            $lines[1] -cne ('scw_secret_key = "{0}"' -f $LoLWatchSecrets.SCW_SECRET_KEY) -or
            $lines[2] -cne ('db_password = "{0}"' -f $LoLWatchSecrets.DB_PASSWORD)) { throw 'Entrée standard Terraform incorrecte.' }
    }
    if ($args[0] -eq 'show') {
        if ($args[1] -eq 'creation.tfplan') { 'Plan simulé : 6 créations.' } else { 'Plan simulé : suppression des ressources restantes.' }
    }
    if ($args[0] -eq 'output') { (Get-SimulatedState).outputs | ConvertTo-Json -Depth 4 -Compress }
    if ($args[0] -eq 'apply' -and $EchecApplySimulation) { $global:LASTEXITCODE = 1 }
    if ($args[0] -eq 'apply' -and $args[-1] -eq 'suppression.tfplan' -and
        -not $ClusterAbsentSimulation -and -not $simulationData.storageRemoved) {
        throw 'Secret caddy-storage non retiré avant la suppression.'
    }
    if ($args[0] -eq 'state' -and $StateNonVideSimulation) { 'scaleway_k8s_cluster.lol' }
}

function Get-SimulatedState {
    $resources = @()
    if (-not $ClusterAbsentSimulation) {
        $resources += @{ type = 'scaleway_k8s_cluster'; name = 'lol'
            instances = @(@{ attributes = @{ kubeconfig = @(@{ config_file = 'simulation' }) } }) }
    }
    return @{ resources = $resources; outputs = @{
        db_host = @{ value = '172.16.0.10' }; db_port = @{ value = 5432 }
        registry_endpoint = @{ value = 'rg.fr-par.scw.cloud/lol-exemple' }
    } }
}

function Invoke-SimulatedKubectl {
    $payload = $input -join [char]10
    Show-SimulatedCommand kubectl $args
    switch -Wildcard ($args -join ' ') {
        'exec -i -n lol deployment/api -c api --request-timeout=20s -- timeout 15 bash -seu' {
            if (-not $Domaine -or $payload.Contains($simulationData.admin) -or
                -not $payload.Contains('/dev/tcp/127.0.0.1/8080') -or -not $payload.Contains('GET /api/admin/sessions HTTP/1.0') -or
                -not $payload.Contains('"$ADMIN_TOKEN" >&3')) { throw 'Contrôle local non conforme.' }
            if ($EchecSessionsSimulation) { $global:LASTEXITCODE = 1; return }
            'HTTP/1.1 200 OK'
            ''
            Get-SimulatedSessionList
        }
        'get nodes *' { '{"items":[{"metadata":{"name":"worker"},"status":{"addresses":[{"type":"ExternalIP","address":"192.0.2.10"}]}}]}' }
        'get hpa *' { @{ items = $simulationData.hpas } | ConvertTo-Json -Depth 6 -Compress }
        'get deployment api *' { if ($ClusterPresentSimulation) { 'deployment.apps/api' } }
        'get */* -n lol *' {
            if ($simulationData.objects[$args[1]]) { $simulationData.objects[$args[1]] | ConvertTo-Json -Depth 10 -Compress }
        }
        'get secret grafana-admin *' {
            if ($args[-1] -cne 'jsonpath={.metadata.resourceVersion}') { throw 'Lecture excessive de grafana-admin.' }
            '1234'
        }
        'get configmap dashboard-lol-watch *' {
            @{ data = @{ 'dashboard-lol-watch.json' = [IO.File]::ReadAllText("$watchRoot/k8s/monitoring/dashboard-lol-watch.json") } } | ConvertTo-Json -Depth 4 -Compress
        }
        'get configmap lol-config *' {
            if ($args[-1] -eq 'json') { @{ data = $simulationData.domains } | ConvertTo-Json -Compress }
            elseif ($args[-1] -ceq 'jsonpath={.data.APP_DOMAIN}') { $simulationData.domains.APP_DOMAIN }
            else { throw 'Lecture inattendue de lol-config.' }
        }
        'delete secret prometheus-auth -n lol --ignore-not-found -o name' {
            $simulationData.hashRemoved = $true
            'secret/prometheus-auth'
        }
        'delete secret caddy-storage -n lol --ignore-not-found --timeout=20s --request-timeout=25s -o name' {
            if ($ReponseSimulation -ne 'O' -or $ClusterAbsentSimulation) { throw 'Retrait de caddy-storage interdit.' }
            $simulationData.storageRemoved = $true
            'secret/caddy-storage'
        }
        'get daemonset caddy -n lol *' { 'daemonset.apps/caddy' }
        'get secret lol-secrets *' {
            if ($args[-1] -cne 'jsonpath={.data.MEDIAMTX_PUBLISH_TOKEN}') { throw 'Lecture excessive du Secret.' }
            [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($LoLWatchSecrets.MEDIAMTX_PUBLISH_TOKEN))
        }
        'get namespace obs *' { if ($simulationData.monitoring -or $ClusterAbsentSimulation -eq $false) { 'obs/true' } }
        'get crd *' {
            if ($simulationData.monitoring -or $args -contains '-l') {
                'customresourcedefinition.apiextensions.k8s.io/podmonitors.monitoring.coreos.com'
                'customresourcedefinition.apiextensions.k8s.io/prometheusrules.monitoring.coreos.com'
            }
        }
        'apply *' {
            if (-not $payload) { throw 'Manifeste absent.' }
            if ($payload.Contains('kind: HorizontalPodAutoscaler')) {
                if ('--server-side' -notin $args -or ($simulationData.updating -and $SansHpaSimulation)) {
                    throw 'Application de HPA inattendue.'
                }
                $null = $payload -match '(?m)^  name: (api|mediamtx)$'
                Write-Host "[Simulation] HPA $($Matches[1]) appliqué côté serveur."
            }
            if ('--dry-run=server' -in $args) {
                if ($payload -match '(?m)^kind: ConfigMap') {
                    if ($payload -notmatch '(?m)^  name: (\w+-config)$') { throw 'ConfigMap inattendue.' }
                    $item = @{ metadata = @{ name = $Matches[1] }; data = @{ file = $payload } }
                }
                else {
                    $null = $payload -match '(?m)^  name: (\w+)$'
                    $key = if ($Matches[1] -eq 'caddy') { 'daemonset/caddy' } else { "deployment/$($Matches[1])" }
                    $item = $simulationData.objects[$key] | ConvertTo-Json -Depth 10 | ConvertFrom-Json
                    $images = [regex]::Matches($payload, '(?m)^          image: (\S+)')
                    $item.spec.template.spec.containers[0].image = $images[$images.Count - 1].Groups[1].Value
                }
                $item | ConvertTo-Json -Depth 10 -Compress
                return
            }
            if ($payload.StartsWith('{')) {
                $obj = $payload | ConvertFrom-Json
                $key = "$($obj.kind)/$($obj.metadata.name)"
                if ($obj.metadata.name -eq 'lol-config' -and $Domaine) {
                    $expected = "app$Domaine-192.0.2.10.sslip.io"
                    if ($obj.data.APP_DOMAIN -cne $expected) { throw 'Préfixe de domaine perdu.' }
                    $simulationData.domains.APP_DOMAIN = $expected
                }
                if ($simulationData.updating) {
                    if ($obj.metadata.name -notin 'lol-config','lol-secrets','scw-registry') { throw 'Écriture inattendue.' }
                    $before = $simulationData.objects[$key].data
                    foreach ($field in $before.Keys) {
                        if ($field -eq 'APP_DOMAIN' -and $Domaine) { continue }
                        if ($obj.data.$field -cne $before[$field]) { throw "Modification de $key." }
                    }
                }
                elseif ($obj.metadata.name -eq 'lol-config') {
                    if ($obj.data.MAX_ACTIVE_SESSIONS -ne '6' -or $obj.data.LOAD_TEST_ROUTE -ne 'false') {
                        throw 'Configuration du déploiement incorrecte.'
                    }
                    foreach ($field in $simulationData.domains.Keys) {
                        if ($obj.data.$field -cne $simulationData.domains[$field]) { throw 'Domaine du déploiement incorrect.' }
                    }
                }
                $simulationData.objects[$key] = $obj
            }
            if ($payload -match 'lol-watch/config-hash: "([a-f0-9]{64})"') {
                $digest = $Matches[1]
                if ($payload -notmatch '(?m)^  name: (api|mediamtx|caddy)$') { throw 'Modèle inconnu.' }
                $key = if ($Matches[1] -eq 'caddy') { 'daemonset/caddy' } else { "deployment/$($Matches[1])" }
                $simulationData.objects[$key] = @{ spec = @{ template = @{ metadata = @{ annotations = @{ 'lol-watch/config-hash' = $digest } } } } }
            }
            $password = $LoLWatchSecrets.GRAFANA_PASSWORD
            if ($password -and $payload.Contains($password)) { throw 'Mot de passe Grafana en clair dans un manifeste.' }
            $encoded = if ($password) { [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($password)) }
            if ($payload.Contains('name: grafana-admin')) {
                if (-not $payload.Contains('namespace: obs') -or -not $payload.Contains('admin-password: "' + $encoded + '"')) {
                    throw 'Secret grafana-admin incorrect.'
                }
                '1234'
            }
            elseif ($encoded -and $payload.Contains($encoded)) { throw 'Mot de passe Grafana hors du Secret grafana-admin.' }
            if ($payload.Contains('kind: Secret') -and $payload.Contains('name: prometheus-auth')) {
                $hash = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($simulationData.hash))
                if (-not $payload.Contains('namespace: lol') -or -not $payload.Contains('hash: "' + $hash + '"')) {
                    throw 'Secret prometheus-auth incorrect.'
                }
                $simulationData.hashStored = $true
                $simulationData.objects['secret/prometheus-auth'] = @{ data = @{ hash = $hash } }
            }
            if ($payload.Contains('"name":"lol-guest"')) {
                $fields = ($payload | ConvertFrom-Json).data
                $simulationData.guest = @{
                    GUEST_AGENT_TOKEN = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($fields.GUEST_AGENT_TOKEN))
                    GUEST_AGENT_EXPIRES_AT = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($fields.GUEST_AGENT_EXPIRES_AT))
                }
                $LoLWatchSecrets.GUEST_AGENT_TOKEN = $simulationData.guest.GUEST_AGENT_TOKEN
            }
        }
    }
}

function Invoke-SimulatedHelm {
    Show-SimulatedCommand helm $args
    if ($args[0] -eq 'get') { '{"version":1}' }
    if ($args[0] -eq 'template') {
        if ($SupervisionModifieeSimulation -and $args[1] -eq 'mon') { '{"version":2}' } else { '{"version":1}' }
    }
    if ($args[0] -eq 'upgrade' -and 'mon' -in $args) {
        if (-not $simulationData.hashStored -or
            "grafana.grafana\.ini.server.domain=$($simulationData.domains.GRAFANA_DOMAIN)" -cnotin $args -or
            "prometheus.prometheusSpec.externalUrl=https://$($simulationData.domains.PROMETHEUS_DOMAIN)" -cnotin $args) {
            throw 'Domaine de supervision ou hachage absent.'
        }
    }
    if ($args[0] -eq 'upgrade') { $simulationData.monitoring = $true }
}

function Invoke-SimulatedClipboard {
    $text = $input -join ''
    if ($text.StartsWith('LOLWATCH2-')) {
        $encoded = $text.Substring(10).Replace('-','+').Replace('_','/')
        $encoded += '=' * ((4 - $encoded.Length % 4) % 4)
        $data = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($encoded)) | ConvertFrom-Json
        # ConvertFrom-Json laisse une chaîne en 5.1 et peut produire un DateTime en 7.
        $expires = [DateTimeOffset]$data.expiresAt
        if ($data.server -cne "https://$($simulationData.domains.APP_DOMAIN)" -or
            $data.agentToken -cne $simulationData.guest.GUEST_AGENT_TOKEN -or $data.agentToken -ceq $LoLWatchSecrets.AGENT_TOKEN -or
            $data.publishToken -cne $LoLWatchSecrets.MEDIAMTX_PUBLISH_TOKEN -or $expires.UtcDateTime.ToString('o') -cne $simulationData.guest.GUEST_AGENT_EXPIRES_AT -or
            [Math]::Abs(($expires - [DateTimeOffset]::UtcNow).TotalSeconds - 14400) -gt 30) {
            throw 'Contenu du code invité incorrect.'
        }
    }
    elseif ($text -cne $LoLWatchSecrets.ADMIN_TOKEN) { throw 'Copie inattendue.' }
    Write-Host '[Simulation] Copie protégée par stdin, nettoyage après 120 s.'
}
