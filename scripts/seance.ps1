# Commun aux deux lanceurs Windows. Les sous-scripts héritent de cette portée
# PowerShell, sans exporter les clés vers les autres processus du poste.
. "$PSScriptRoot\seance-tools.ps1"
$watchRoot = Split-Path -Parent $PSScriptRoot
$modulePath = Join-Path $watchRoot 'infra-kapsule'
$kubeconfig = Join-Path $watchRoot '.tools\kubeconfig-lol.yaml'
$LoLWatchSecrets = @{}
$LoLWatchSimulation = $Simulation.IsPresent
if ($LoLWatchSimulation) { . "$PSScriptRoot\seance-simulation.ps1" }
$kubectl = Get-WatchTool kubectl
$docker = Get-WatchTool Docker

function Test-WatchPrerequisites([switch]$Creation) {
    $required = @('infra-kapsule\main.tf', 'infra-kapsule\outputs.tf', 'infra-kapsule\variables.tf',
        'infra-kapsule\providers.tf', 'infra-kapsule\versions.tf', 'scripts\terraform-scaleway.ps1',
        'scripts\kubectl.ps1', 'scripts\helm.ps1', 'scripts\install-monitoring.ps1', 'scripts\docker-credential-lolwatch.cmd')
    if (-not $LoLWatchSimulation) {
        $required += 'infra-kapsule\terraform.tfvars'
        if (-not $Creation) { $required += 'infra-kapsule\terraform.tfstate' }
    }
    if ($Creation) {
        $required += 'Dockerfile', '.dockerignore', 'global.json', 'Directory.Build.props', 'NuGet.Config',
            'src\LoLWatch.Core\LoLWatch.Core.csproj', 'src\LoLWatch.Core\packages.lock.json',
            'src\LoLWatch.Web\LoLWatch.Web.csproj', 'src\LoLWatch.Web\packages.lock.json',
            'scripts\configure-k8s.ps1', 'scripts\access-code.ps1',
            'scripts\copy-seance.ps1', 'k8s\monitoring\dashboard-lol-watch.json',
            'k8s\monitoring\kps-values.yaml', 'k8s\monitoring\adapter-values.yaml'
        foreach ($name in 'api','rbac','mediamtx','caddy','hpa-api','hpa-video','podmonitor','debit') {
            $required += "k8s\$name.yaml"
        }
    }
    foreach ($file in $required) {
        if (-not (Test-Path -LiteralPath (Join-Path $watchRoot $file) -PathType Leaf)) {
            throw "Fichier absent : $file. Vérifier le dossier du TP et son état local."
        }
    }
    $os = & $docker info --format '{{.OSType}}'
    if ($LASTEXITCODE -ne 0 -or $os -ne 'linux') { throw 'Démarrer Docker Desktop en mode conteneurs Linux.' }
    # Le DOCKER_CONFIG isolé du registre ne contient pas les contextes de Docker Desktop.
    $endpoint = & $docker context inspect --format '{{.Endpoints.docker.Host}}'
    if ($LASTEXITCODE -ne 0 -or -not $endpoint) { throw 'Contexte Docker Desktop introuvable.' }
    return $endpoint
}

function Read-WatchInfrastructure {
    $null = Read-WatchSecret SCW_ACCESS_KEY "Clé d'accès Scaleway"
    $key = Read-WatchSecret SCW_SECRET_KEY 'Clé secrète Scaleway'
    if ($key -cnotmatch '\A[A-Za-z0-9-]{36}\z') { throw 'Clé secrète Scaleway invalide (36 caractères).' }
    $password = Read-WatchSecret DB_PASSWORD 'Mot de passe PostgreSQL (16 à 128, majuscule, minuscule, chiffre et - ou _)'
    Assert-WatchDatabasePassword $password
}

function Read-WatchApplication {
    $generate = (Read-Host 'Générer ADMIN_TOKEN, AGENT_TOKEN et MEDIAMTX_PUBLISH_TOKEN ? (O/N)') -eq 'O'
    $tokens = @('ADMIN_TOKEN', 'AGENT_TOKEN', 'MEDIAMTX_PUBLISH_TOKEN')
    foreach ($name in @('RIOT_API_KEY') + $tokens) {
        if ($generate -and $name -in $tokens) { $LoLWatchSecrets[$name] = New-WatchToken }
        $value = Read-WatchSecret $name "$name (saisie masquée)"
        if ($value -cnotmatch '\A[A-Za-z0-9_-]{16,256}\z') {
            throw "$name invalide. Utiliser 16 à 256 lettres, chiffres, tirets ou underscores."
        }
    }
    if (@($LoLWatchSecrets[$tokens] | Select-Object -Unique).Count -ne 3) {
        throw 'Les trois jetons applicatifs doivent être différents.'
    }
    $grafana = Read-WatchSecret GRAFANA_PASSWORD 'Mot de passe Grafana (16 caractères minimum)'
    if ($grafana.Length -lt 16) { throw 'Mot de passe Grafana trop court.' }
    return $generate
}

function Invoke-WatchTerraform {
    & "$PSScriptRoot\terraform-scaleway.ps1" -Module kapsule -TerraformArguments $args
    if ($LASTEXITCODE -ne 0) { throw "Échec de Terraform $($args[0])." }
}

function Invoke-WatchKubectl {
    & $kubectl @args
    if ($LASTEXITCODE -ne 0) { throw "Échec de kubectl $($args[0]) $($args[1])." }
}

function Get-WatchState {
    if ($LoLWatchSimulation) { return Get-SimulatedState }
    try { return [IO.File]::ReadAllText("$modulePath\terraform.tfstate") | ConvertFrom-Json }
    catch { throw "Lecture de l'état Terraform impossible. Vérifier infra-kapsule\terraform.tfstate." }
}

function Export-WatchKubeconfig($State) {
    $clusters = @($State.resources | Where-Object { $_.type -eq 'scaleway_k8s_cluster' -and $_.name -eq 'lol' })
    if ($clusters.Count -ne 1 -or $clusters[0].instances.Count -ne 1) { return $false }
    $configs = $clusters[0].instances[0].attributes.kubeconfig
    if (-not $configs -or -not $configs[0].config_file) { return $false }
    if ($LoLWatchSimulation) { Write-Host '[Simulation] state -> .tools\kubeconfig-lol.yaml (en mémoire)' }
    else {
        $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $kubeconfig))
        if ((Test-Path -LiteralPath $kubeconfig) -and ((Get-Item -LiteralPath $kubeconfig).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Le kubeconfig ne doit pas être un lien.'
        }
        [IO.File]::WriteAllText($kubeconfig, $configs[0].config_file, [Text.UTF8Encoding]::new($false))
    }
    return $true
}

function Get-WatchRegistry([string]$Endpoint) {
    if ($Endpoint -cnotmatch '\A(rg\.(?:fr-par|nl-ams|pl-waw)\.scw\.cloud)/lol-[a-z0-9-]+\z') {
        throw 'Adresse du registre privé inattendue. Vérifier registry_endpoint.'
    }
    return $Matches[1]
}

# Docker peut écrire la clé de login dans config.json. Le helper isolé ignore
# store et ne fournit la clé que depuis le processus push, pour ce seul registre.
function Invoke-RegistryDocker([string]$Registry, [string[]]$Command) {
    if ($LoLWatchSimulation) {
        if ($Command[0] -eq 'login') { $LoLWatchSecrets.SCW_SECRET_KEY | & $docker @Command }
        else { & $docker @Command }
        if ($LASTEXITCODE -ne 0) { throw "Échec de docker $($Command[0])." }
        return
    }
    $config = Join-Path ([IO.Path]::GetTempPath()) "lolwatch-docker-$([Guid]::NewGuid().ToString('N'))"
    $null = [IO.Directory]::CreateDirectory($config)
    $process = $null
    try {
        [IO.File]::WriteAllText("$config\config.json", '{"credsStore":"lolwatch"}')
        $start = [Diagnostics.ProcessStartInfo]::new((Get-Command docker.exe -CommandType Application | Select-Object -First 1).Source)
        $start.UseShellExecute = $false
        $start.Arguments = $Command -join ' '
        $start.EnvironmentVariables['DOCKER_CONFIG'] = $config
        $start.EnvironmentVariables.Remove('DOCKER_CONTEXT')
        $start.EnvironmentVariables['DOCKER_HOST'] = $dockerEndpoint
        $start.EnvironmentVariables['PATH'] = "$PSScriptRoot;$env:PATH"
        $start.EnvironmentVariables['LOLWATCH_REGISTRY'] = $Registry
        $start.RedirectStandardInput = $Command[0] -eq 'login'
        if ($Command[0] -eq 'push') { $start.EnvironmentVariables['LOLWATCH_REGISTRY_KEY'] = $LoLWatchSecrets.SCW_SECRET_KEY }
        $process = [Diagnostics.Process]::Start($start)
        if ($start.RedirectStandardInput) {
            $process.StandardInput.WriteLine($LoLWatchSecrets.SCW_SECRET_KEY)
            $process.StandardInput.Close()
        }
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw "Échec de docker $($Command[0])." }
    }
    finally {
        if ($process) { $process.Dispose() }
        [IO.File]::Delete("$config\config.json")
        [IO.Directory]::Delete($config)
    }
}

function Wait-WatchDeployment {
    foreach ($resource in 'deployment/api', 'deployment/mediamtx', 'daemonset/caddy') {
        Invoke-WatchKubectl rollout status $resource -n lol --timeout=5m
    }
}

function Wait-WatchSite {
    $domain = Invoke-WatchKubectl get configmap lol-config -n lol -o 'jsonpath={.data.APP_DOMAIN}'
    if ($domain -cnotmatch '\Aapp\.(?:[0-9]{1,3}\.){3}[0-9]{1,3}\.sslip\.io\z') { throw 'Domaine du site invalide.' }
    $site = "https://$domain"
    if ($LoLWatchSimulation) { Write-Host "[Simulation] GET $site/health"; return $site }
    Write-Host "Vérification du certificat et de $site/health…"
    for ($i = 0; $i -lt 24; $i++) {
        try {
            $health = Invoke-RestMethod -Uri "$site/health" -TimeoutSec 10 -MaximumRedirection 0
            if ($health.status -eq 'ok') { return $site }
        }
        catch { } # Caddy peut encore attendre son certificat.
        Start-Sleep -Seconds 5
    }
    throw "Le site $site ne répond pas correctement en HTTPS. Vérifier Caddy et les pods."
}
