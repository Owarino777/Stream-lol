# Chargé uniquement dans la portée du lanceur -Simulation. Les vrais sous-scripts
# construisent leurs manifests et transportent leurs entrées standard habituelles.
Write-Host '[Simulation] Aucun appel externe, aucun fichier de séance, aucun accès au presse-papiers.'
$simulationData = @{
    prompts = @{}
    monitoring = $false
    domains = @{
        PUBLIC_IP = '192.0.2.10'
        APP_DOMAIN = 'app-192.0.2.10.sslip.io'
        GRAFANA_DOMAIN = 'grafana-192.0.2.10.sslip.io'
        PROMETHEUS_DOMAIN = 'prometheus-192.0.2.10.sslip.io'
    }
}

function Read-Host([string]$Prompt, [switch]$AsSecureString) {
    if ($AsSecureString) {
        if ($simulationData.prompts.ContainsKey($Prompt)) { throw 'Secret demandé deux fois.' }
        $simulationData.prompts[$Prompt] = $true
        Write-Host "[Simulation] $Prompt [masqué]"
        $value = if ($Prompt -like 'Clé secrète*') { [Guid]::NewGuid().ToString() } else { 'Ab9-' + (New-WatchToken) }
        if ($Prompt -like 'Mot de passe Grafana*') { $value += ' é$&"' }
        return ConvertTo-SecureString $value -AsPlainText -Force
    }
    $answer = if ($Prompt -like 'Générer*') { $GenerationSimulation }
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
        'context' { 'npipe:////./pipe/simulation' }
        'login' {
            if ($payload -cne $LoLWatchSecrets.SCW_SECRET_KEY -or '--password-stdin' -notin $args) { throw 'Login sans stdin.' }
        }
        'push' { Write-Host '[Simulation] Clé du registre limitée au processus enfant.' }
    }
}

function Invoke-SimulatedTerraform {
    Show-SimulatedCommand terraform $args
    if ('-destroy' -in $args -and -not $ClusterAbsentSimulation -and -not $simulationData.hashRemoved) {
        throw 'Secret prometheus-auth non retiré avant le plan de suppression.'
    }
    if ($args[0] -in 'plan','apply') {
        $lines = ($input -join '') -split '\n'
        if ($lines[0] -cne $LoLWatchSecrets.SCW_ACCESS_KEY -or $lines[1] -cne $LoLWatchSecrets.SCW_SECRET_KEY -or
            $lines[2] -cne $LoLWatchSecrets.DB_PASSWORD) { throw 'Entrée standard Terraform incorrecte.' }
    }
    if ($args[0] -eq 'show') {
        if ($args[1] -eq 'creation.tfplan') { 'Plan simulé : 6 créations.' } else { 'Plan simulé : suppression des ressources restantes.' }
    }
    if ($args[0] -eq 'output') { (Get-SimulatedState).outputs | ConvertTo-Json -Depth 4 -Compress }
    if ($args[0] -eq 'apply' -and $EchecApplySimulation) { $global:LASTEXITCODE = 1 }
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
        'get nodes *' { '{"items":[{"metadata":{"name":"worker"},"status":{"addresses":[{"type":"ExternalIP","address":"192.0.2.10"}]}}]}' }
        'get hpa *' { '{"items":[]}' }
        'get configmap lol-config *' {
            if ($args[-1] -eq 'json') { @{ data = $simulationData.domains } | ConvertTo-Json -Compress }
            elseif ($args[-1] -ceq 'jsonpath={.data.APP_DOMAIN}') { $simulationData.domains.APP_DOMAIN }
            else { throw 'Lecture inattendue de lol-config.' }
        }
        'delete secret prometheus-auth -n lol --ignore-not-found -o name' {
            $simulationData.hashRemoved = $true
            'secret/prometheus-auth'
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
            $password = $LoLWatchSecrets.GRAFANA_PASSWORD
            if ($payload.Contains($password)) { throw 'Mot de passe Grafana en clair dans un manifeste.' }
            if ($payload.Contains('kind: ConfigMap') -and $payload.Contains('name: lol-secrets')) {
                if (-not $payload.Contains("MAX_ACTIVE_SESSIONS: '6'") -or -not $payload.Contains("LOAD_TEST_ROUTE: 'false'")) {
                    throw 'Configuration de séance incorrecte.'
                }
                foreach ($key in $simulationData.domains.Keys) {
                    if (-not $payload.Contains("${key}: '$($simulationData.domains[$key])'")) {
                        throw "Domaine ou IP incorrect dans lol-config ($key)."
                    }
                }
            }
            $encoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($password))
            if ($payload.Contains('name: grafana-admin')) {
                if (-not $payload.Contains('namespace: obs') -or -not $payload.Contains('admin-password: "' + $encoded + '"')) {
                    throw 'Secret grafana-admin incorrect.'
                }
                '1234'
            }
            elseif ($payload.Contains($encoded)) { throw 'Mot de passe Grafana hors du Secret grafana-admin.' }
            if ($payload.Contains('kind: Secret') -and $payload.Contains('name: prometheus-auth')) {
                $hash = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($simulationData.hash))
                if (-not $payload.Contains('namespace: lol') -or -not $payload.Contains('hash: "' + $hash + '"')) {
                    throw 'Secret prometheus-auth incorrect.'
                }
                $simulationData.hashStored = $true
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
        if ($data.agentToken -cne $simulationData.guest.GUEST_AGENT_TOKEN -or $data.agentToken -ceq $LoLWatchSecrets.AGENT_TOKEN -or
            $data.publishToken -cne $LoLWatchSecrets.MEDIAMTX_PUBLISH_TOKEN -or $data.expiresAt -ne $simulationData.guest.GUEST_AGENT_EXPIRES_AT -or
            [Math]::Abs(([DateTimeOffset]$data.expiresAt - [DateTimeOffset]::UtcNow).TotalSeconds - 14400) -gt 30) {
            throw 'Contenu du code invité incorrect.'
        }
    }
    elseif ($text -cne $LoLWatchSecrets.ADMIN_TOKEN) { throw 'Copie inattendue.' }
    Write-Host '[Simulation] Copie protégée par stdin, nettoyage après 120 s.'
}
