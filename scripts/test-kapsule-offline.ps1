# Verification sans kubeconfig, sans state, sans identifiants. Seuls les charts,
# images et schemas publics peuvent etre telecharges. Un seul conteneur a la fois.
param([ValidateSet('All', 'Helm', 'Manifests', 'MediaMTX', 'Terraform')][string]$Check = 'All')
$ErrorActionPreference = 'Stop'
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$root = Split-Path -Parent $PSScriptRoot
$k8s = Join-Path $root 'k8s'

function Test-KubernetesYaml([string[]]$Yaml) {
    $catalog = 'https://raw.githubusercontent.com/datreeio/CRDs-catalog/main/{{.Group}}/{{.ResourceKind}}_{{.ResourceAPIVersion}}.json'
    $Yaml | & docker run --rm --cpus 2 -i ghcr.io/yannh/kubeconform -n 1 -strict -ignore-missing-schemas -summary `
        -schema-location default -schema-location $catalog
    if ($LASTEXITCODE -ne 0) { throw 'Echec de kubeconform.' }
}

function Get-ChartYaml($Release, $Chart, $Version, $Values) {
    $yaml = & docker run --rm --cpus 2 --mount "type=bind,source=$k8s\monitoring,target=/monitoring,readonly" `
        alpine/helm:3.22.2 template $Release $Chart --repo https://prometheus-community.github.io/helm-charts `
        --kube-version 1.37.4 --version $Version -n obs --values "/monitoring/$Values"
    if ($LASTEXITCODE -ne 0 -or -not $yaml) { throw "Echec du rendu de $Chart." }
    $count = @($yaml -match '^kind:').Count
    $pvc = @($yaml -match '^kind:\s*PersistentVolumeClaim\s*$').Count
    Write-Host "$Release ($Chart $Version) : $count objets, $pvc PVC."
    if (-not $count) { throw "Aucun objet rendu pour $Chart." }
    if ($pvc -or $yaml -match '^  (storage|volumeClaimTemplates):') { throw 'Stockage persistant inattendu.' }
    $yaml
}

if ($Check -in 'All', 'Helm') {
    $mon = Get-ChartYaml mon kube-prometheus-stack 96.2.1 kps-values.yaml
    $adapt = Get-ChartYaml adapt prometheus-adapter 5.4.4 adapter-values.yaml
    Test-KubernetesYaml ($mon + $adapt)
}
if ($Check -in 'All', 'Manifests') {
    $manifests = foreach ($file in Get-ChildItem -LiteralPath $k8s -File -Filter '*.yaml') {
        '---'
        Get-Content -LiteralPath $file.FullName -Encoding UTF8
    }
    Test-KubernetesYaml $manifests

    # kubeconform checks the ConfigMap schema, not the Caddyfile served by each worker.
    $source = [IO.File]::ReadAllText("$k8s\caddy.yaml")
    $relay = [regex]::Match($source, '(?ms)^  Caddyfile: \|\r?\n(.+?)^  site\.caddy:').Groups[1].Value
    $site = [regex]::Match($source, '(?ms)^  site\.caddy: \|\r?\n(.+?)^---').Groups[1].Value
    $image = [regex]::Match($source, '(?m)^\s+image: (caddy:[\d.]+)\s*$').Groups[1].Value
    if (-not $relay -or -not $site -or -not $image) { throw 'Configuration Caddy absente.' }
    foreach ($config in @($relay, ($relay + $site))) {
        ($config -replace '(?m)^    ', '').Replace('ORIGINE_RELAIS', 'https://video.example.com') |
            & docker run --rm --cpus 1 --network none -i -e APP_DOMAIN=app.example.com --entrypoint caddy $image validate --config - --adapter caddyfile
        if ($LASTEXITCODE -ne 0) { throw 'Echec de la validation de Caddy.' }
    }
}

if ($Check -in 'All', 'MediaMTX') {
    # Reprendre la configuration exacte du relais. Seule la boucle locale du poste est publiee.
    $source = [IO.File]::ReadAllText("$k8s\mediamtx.yaml")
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
