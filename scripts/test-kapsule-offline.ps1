# Verification sans kubeconfig, sans state, sans identifiants. Seuls les charts,
# images et schemas publics peuvent etre telecharges. Un seul conteneur a la fois.
param([ValidateSet('All', 'Simulation', 'Helm', 'Manifests', 'MediaMTX', 'Terraform')][string]$Check = 'All')
$ErrorActionPreference = 'Stop'
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$root = Split-Path -Parent $PSScriptRoot
$k8s = Join-Path $root 'k8s'

function Test-KubernetesYaml([string[]]$Yaml) {
    if ($Yaml -match '^kind:\s*(Cilium(Clusterwide)?)?NetworkPolicy\s*$') {
        throw 'Nouvelle politique reseau. Verifier le passage de Caddy (lol) vers Grafana et Prometheus (obs).'
    }
    $catalog = 'https://raw.githubusercontent.com/datreeio/CRDs-catalog/main/{{.Group}}/{{.ResourceKind}}_{{.ResourceAPIVersion}}.json'
    $Yaml | & docker run --rm --cpus 2 -i ghcr.io/yannh/kubeconform -n 1 -strict -ignore-missing-schemas -summary `
        -schema-location default -schema-location $catalog
    if ($LASTEXITCODE -ne 0) { throw 'Echec de kubeconform.' }
}

function Get-ChartYaml($Release, $Chart, $Version, $Values) {
    $monitoring = Join-Path $k8s 'monitoring'
    $yaml = & docker run --rm --cpus 2 --mount "type=bind,source=$monitoring,target=/monitoring,readonly" `
        alpine/helm:3.22.2 template $Release $Chart --repo https://prometheus-community.github.io/helm-charts `
        --kube-version 1.37.4 --version $Version -n obs --values "/monitoring/$Values" @args
    if ($LASTEXITCODE -ne 0 -or -not $yaml) { throw "Echec du rendu de $Chart." }
    $count = @($yaml -match '^kind:').Count
    $pvc = @($yaml -match '^kind:\s*PersistentVolumeClaim\s*$').Count
    Write-Host "$Release ($Chart $Version) : $count objets, $pvc PVC."
    if (-not $count) { throw "Aucun objet rendu pour $Chart." }
    if ($pvc -or $yaml -match '^  (storage|volumeClaimTemplates):') { throw 'Stockage persistant inattendu.' }
    $yaml
}

if ($Check -in 'All', 'Simulation') {
    # Les trois champs fournis sur stdin doivent rester absents du plan et du state.
    $variables = [IO.File]::ReadAllText("$root/infra-kapsule/variables.tf")
    $provider = [IO.File]::ReadAllText("$root/infra-kapsule/providers.tf")
    foreach ($name in 'scw_access_key','scw_secret_key','db_password') {
        $block = [regex]::Match($variables, ('(?ms)^variable "' + $name + '" \{.*?^\}')).Value
        if ($block -notmatch '(?m)^\s+ephemeral\s*=\s*true\s*$' -or
            $block -notmatch '(?m)^\s+sensitive\s*=\s*true\s*$') { throw "Variable Terraform non protegee : $name." }
        if ($name.StartsWith('scw_') -and $provider -notmatch ('(?m)^\s+' + $name.Substring(4) + '\s*=\s*var\.' + $name + '\s*$')) {
            throw "Variable du fournisseur absente : $name."
        }
    }
    & "$PSScriptRoot/test-k8s-update.ps1"
    # Les doubles de deploiement-simulation.ps1 verifient egalement stdin et les arguments des outils.
    $start = & "$PSScriptRoot/demarrer-deploiement.ps1" -Simulation 6>&1 | Out-String -Width 4096
    $prefix = if ([IO.Path]::DirectorySeparatorChar -eq '\') { '.\scripts\' } else { './scripts/' }
    if ($LASTEXITCODE -ne 0 -or -not $start.Contains('Grafana : https://grafana-192.0.2.10.sslip.io') -or
        -not $start.Contains('Prometheus : https://prometheus-192.0.2.10.sslip.io') -or
        -not $start.Contains($prefix + 'grafana.ps1') -or -not $start.Contains($prefix + 'prometheus.ps1')) {
        throw 'Simulation de demarrage incomplete. Verifier les adresses et les tunnels.'
    }
    $end = & "$PSScriptRoot/supprimer-deploiement.ps1" -Simulation 6>&1 | Out-String -Width 4096
    if ($LASTEXITCODE -ne 0 -or $end -notmatch '(?s)delete secret prometheus-auth -n lol .*?rollout restart daemonset/caddy .*?helm uninstall') {
        throw 'Simulation de suppression incomplete. Verifier le retrait du Secret et le redemarrage de Caddy.'
    }
    if ($end -notmatch '(?s)suppression\.tfplan.*?\(O/N\) O.*?delete secret caddy-storage -n lol .*?terraform apply -var-file=/dev/stdin -input=false suppression\.tfplan.*?State Terraform vide') {
        throw 'Retrait de caddy-storage absent ou mal place.'
    }
    $cancel = & "$PSScriptRoot/supprimer-deploiement.ps1" -Simulation -ReponseSimulation N 6>&1 3>&1 | Out-String -Width 4096
    if ($LASTEXITCODE -ne 0 -or $cancel -match 'delete secret caddy-storage|terraform apply') { throw 'Annulation destructive.' }
    $absent = & "$PSScriptRoot/supprimer-deploiement.ps1" -Simulation -ClusterAbsentSimulation 6>&1 3>&1 | Out-String -Width 4096
    if ($LASTEXITCODE -ne 0 -or $absent -match '\[Simulation\] kubectl ' -or $absent -notmatch 'State Terraform vide') {
        throw 'Contexte utilise sans cluster dans le state.'
    }
    Write-Host '[OK] Supervision, domaines, retrait des Secrets, annulation et cluster absent.'
}

if ($Check -in 'All', 'Helm') {
    $mon = Get-ChartYaml mon kube-prometheus-stack 96.2.1 kps-values.yaml `
        --set-string 'grafana.grafana\.ini.server.domain=grafana.example.com' `
        --set-string 'prometheus.prometheusSpec.externalUrl=https://prometheus.example.com'
    foreach ($line in 'domain = grafana.example.com', 'root_url = https://%(domain)s/', 'cookie_secure = true',
        'cookie_samesite = strict', 'allow_embedding = false', 'allow_sign_up = false',
        'reloadStrategy: ProcessSignal', 'enableAdminAPI: false') {
        if ($line -cnotin $mon.Trim()) { throw "Parametre absent du rendu Helm : $line" }
    }
    if (($mon -join [char]10) -cnotmatch '\[auth\.anonymous\]\s+enabled = false' -or
        $mon -match '^\s*-\s+--web\.enable-(lifecycle|admin-api)') { throw 'Verifier les acces web du rendu Helm.' }
    $adapt = Get-ChartYaml adapt prometheus-adapter 5.4.4 adapter-values.yaml
    Test-KubernetesYaml ($mon + $adapt)
}
if ($Check -in 'All', 'Manifests') {
    . "$PSScriptRoot/k8s-components.ps1"
    $manifests = foreach ($file in Get-ChildItem -LiteralPath $k8s -File -Filter '*.yaml') {
        '---'
        if ($file.Name -eq 'caddy.yaml') { Expand-WatchCaddyStorage ([IO.File]::ReadAllText($file.FullName)) }
        else { Get-Content -LiteralPath $file.FullName -Encoding UTF8 }
    }
    Test-KubernetesYaml $manifests
}

if ($Check -in 'All', 'Manifests', 'Simulation') {
    # kubeconform checks the ConfigMap schema, not the Caddyfile served by each worker.
    $source = [IO.File]::ReadAllText("$k8s/caddy.yaml")
    $relay = [regex]::Match($source, '(?ms)^  Caddyfile: \|\r?\n(.+?)^  site\.caddy:').Groups[1].Value
    $site = [regex]::Match($source, '(?ms)^  site\.caddy: \|\r?\n(.+?)^---').Groups[1].Value
    $image = [regex]::Match($source, '(?m)^\s+image: (caddy:[\d.]+)\s*$').Groups[1].Value
    if (-not $relay -or -not $site -or -not $image) { throw 'Configuration Caddy absente.' }
    if ($relay -match 'GRAFANA_DOMAIN|PROMETHEUS_DOMAIN|\.obs\.svc' -or
        [regex]::Matches($site, '\.obs\.svc').Count -ne 2) { throw 'Exposition de obs inattendue.' }
    # Isoler chaque hote avant de verifier l'ordre des directives de sa route.
    $grafana = [regex]::Match($site, '(?ms)^( +)\{\$GRAFANA_DOMAIN\} \{(.+?)^\1\}\r?$').Groups[2].Value
    $prom = [regex]::Match($site, '(?ms)^( +)\{\$PROMETHEUS_DOMAIN\} \{(.+?)^\1\}\r?$').Groups[2].Value
    if (($grafana.Trim() -replace '\s+', ' ') -cne 'import security reverse_proxy mon-grafana.obs.svc.cluster.local:80') {
        throw 'Proxy Grafana incorrect.'
    }
    $prom = $prom.Trim() -replace '\s+', ' '
    foreach ($rule in 'import security', '@admin path /api/v1/admin /api/v1/admin/*',
        '@autreMethode not method GET HEAD POST', '@autrePost { method POST not path /api/v1/query* }') {
        if (-not $prom.Contains("$rule ")) { throw "Regle Prometheus manquante : $rule" }
    }
    $protected = @(
        'route { basic_auth { admin {env.PROMETHEUS_HASH} }'
        'respond @admin 403 respond @autreMethode 405 respond @autrePost 405'
        'reverse_proxy prometheus-operated.obs.svc.cluster.local:9090 { header_up -Authorization } }'
    ) -join ' '
    if (-not $prom.EndsWith($protected)) { throw 'Proxy Prometheus sans basic_auth ou filtres de lecture incorrects.' }
    if (-not ($site -replace '\s+', ' ').Contains('(sans-supervision) { {$GRAFANA_DOMAIN}, {$PROMETHEUS_DOMAIN} { import security respond 503 } }') -or
        -not $site.Contains('import {$MONITORING_ROUTES:sans-supervision}') -or
        -not $source.Contains('secretKeyRef: {name: prometheus-auth, key: hash, optional: true}') -or
        -not $source.Contains('export MONITORING_ROUTES=supervision')) { throw 'Choix des routes de supervision incorrect.' }
    Write-Host '[OK] Blocs Caddy du site, authentification et lecture seule de Prometheus.'
    if ($Check -eq 'Simulation') { return }
    foreach ($mode in 'relais', 'site', 'supervision') {
        $config = $relay
        $envArgs = @('-e', 'APP_DOMAIN=app.example.com', '-e', 'GRAFANA_DOMAIN=grafana.example.com', '-e', 'PROMETHEUS_DOMAIN=prometheus.example.com')
        if ($mode -ne 'relais') { $config += $site }
        if ($mode -eq 'supervision') {
            $envArgs += @('-e', 'MONITORING_ROUTES=supervision', '-e', ('PROMETHEUS_HASH=$2a$14$' + ('.' * 53)))
        }
        ($config -replace '(?m)^    ', '').Replace('ORIGINE_RELAIS', 'https://video.example.com') |
            & docker run --rm --cpus 1 --network none -i @envArgs --entrypoint caddy $image validate --config - --adapter caddyfile
        if ($LASTEXITCODE -ne 0) { throw "Echec de la validation de Caddy ($mode)." }
    }
}

if ($Check -in 'All', 'MediaMTX') {
    # Reprendre la configuration exacte du relais. Seule la boucle locale du poste est publiee.
    $source = [IO.File]::ReadAllText("$k8s/mediamtx.yaml")
    $config = [regex]::Match($source, '(?ms)^  mediamtx\.yml: \|\r?\n(.+?)^---').Groups[1].Value
    if (-not $config) { throw 'Configuration MediaMTX absente.' }
    $config = ($config -replace '(?m)^    ', '').Replace('IP_PUBLIQUE', '127.0.0.1').Replace('ORIGINE_RELAIS', 'https://127.0.0.1')
    $config = $config.Replace('ORIGINE_SITE', 'app.example.com')
    $file = New-TemporaryFile
    $id = $null
    try {
        [IO.File]::WriteAllText($file.FullName, $config)
        $id = & docker run --rm --cpus 2 -d -p 127.0.0.1::9998 -e MTX_METRICS=yes `
            --mount "type=bind,source=$($file.FullName),target=/mediamtx.yml,readonly" bluenviron/mediamtx:1.21.3
        if ($LASTEXITCODE -ne 0 -or $id -notmatch '^[a-f0-9]{64}$') { throw 'Echec du lancement de MediaMTX.' }
        $address = & docker port $id 9998/tcp
        if ($LASTEXITCODE -ne 0 -or $address -notmatch '^127\.0\.0\.1:\d+$') { throw 'Port local indisponible.' }
        Start-Sleep -Seconds 1
        $metrics = (Invoke-WebRequest -UseBasicParsing -Uri "http://$address/metrics" -TimeoutSec 5 -MaximumRedirection 0).Content
        if ($metrics -is [byte[]]) { $metrics = [Text.Encoding]::UTF8.GetString($metrics) }
        $counters = $metrics -split "\n" -match '^paths_\w*bytes'
        $counters
        if (-not ($counters -match '^paths_outbound_bytes[\s{]')) { throw 'Compteur de debit a revoir.' }
    }
    finally {
        try {
            if ($id -match '^[a-f0-9]{64}$') {
                & docker stop --time 3 $id | Out-Null
                if ($LASTEXITCODE -ne 0) { throw "Verifier le retrait du conteneur $id." }
            }
        }
        finally { Remove-Item -LiteralPath $file.FullName }
    }
}

if ($Check -in 'All', 'Terraform') {
    # Le cache Linux du provider vient de terraform init. Ne jamais monter tout le module.
    $module = Join-Path $root 'infra-kapsule'
    $test = 'tests/kapsule.tftest.hcl'
    $suite = [IO.File]::ReadAllText("$module/$test")
    if ($suite -notmatch '(?m)^mock_provider "scaleway" \{\}' -or $suite -match 'command\s*=\s*apply') {
        throw 'Verifier le provider simule et les commandes des tests.'
    }
    $mounts = foreach ($name in @((Get-ChildItem -LiteralPath $module -Filter '*.tf' -File).Name) + @('.terraform.lock.hcl', $test)) {
        '--mount'
        "type=bind,source=$module/$name,target=/work/$name,readonly"
    }
    $image = 'hashicorp/terraform:1.17.1'
    & docker run --rm --cpus 2 --network none @mounts -w /work $image fmt -check -recursive -diff
    if ($LASTEXITCODE -ne 0) { throw 'Echec de terraform fmt.' }
    $providers = "type=bind,source=$module/.terraform/providers,target=/work/.terraform/providers,readonly"
    & docker run --rm --cpus 2 --network none @mounts --mount $providers -w /work $image validate
    if ($LASTEXITCODE -ne 0) { throw 'Echec de terraform validate. Verifier le cache Linux du provider.' }
    & docker run --rm --cpus 2 --network none @mounts --mount $providers -w /work $image test "-filter=$test"
    if ($LASTEXITCODE -ne 0) { throw 'Echec des tests Terraform simules.' }
}
