param(
    [switch]$Simulation,
    [ValidateSet('O','N')][string]$ReponseSimulation = 'O',
    [ValidateSet('O','N')][string]$GenerationSimulation = 'O',
    [switch]$EchecApplySimulation
)
$ErrorActionPreference = 'Stop'
if (-not $Simulation -and $PSBoundParameters.Count) { throw 'Les options de simulation nécessitent -Simulation.' }
. "$PSScriptRoot\seance.ps1"
$creationLancee = $false
$etape = 'prérequis'
try {
    Write-Host 'Durée estimée ~20 min. Coût estimé ~0,05 €/h, au maximum 0,10 €/h avec 3 workers.'
    $dockerEndpoint = Test-WatchPrerequisites -Creation
    $sha = git --no-optional-locks -C $watchRoot rev-parse --short HEAD
    if ($LASTEXITCODE -ne 0 -or $sha -cnotmatch '\A[a-f0-9]{4,64}\z') { throw 'Commit Git local introuvable.' }
    $etape = 'saisie des clés'
    Read-WatchInfrastructure
    $generated = Read-WatchApplication

    $etape = 'plan de création'
    Invoke-WatchTerraform init -input=false
    Invoke-WatchTerraform plan '-out=creation.tfplan'
    Invoke-WatchTerraform show creation.tfplan
    if ((Read-Host 'Créer ces ressources ? (O/N)') -ne 'O') {
        Write-Host 'Création annulée. Aucun apply exécuté.'
        return
    }

    $etape = 'création Terraform'
    $creationLancee = $true # Même un apply en échec peut avoir créé des ressources.
    Invoke-WatchTerraform apply creation.tfplan
    $etape = 'sorties Terraform et kubeconfig'
    $outputs = (Invoke-WatchTerraform output -json | Out-String) | ConvertFrom-Json
    $endpoint = $outputs.registry_endpoint.value
    $registry = Get-WatchRegistry $endpoint
    $databaseHost = $outputs.db_host.value
    $databasePort = [int]$outputs.db_port.value
    if (-not $databaseHost -or $databasePort -lt 1 -or $databasePort -gt 65535) { throw 'Sorties db_host ou db_port invalides.' }
    Write-Host "PostgreSQL $databaseHost (port $databasePort). Registre $endpoint."
    if (-not (Export-WatchKubeconfig (Get-WatchState))) { throw 'Kubeconfig du cluster lol absent du state.' }
    $etape = 'attente des workers'
    Invoke-WatchKubectl wait --for=condition=Ready nodes --all --timeout=10m

    $etape = 'connexion, construction et publication Docker'
    $image = "$endpoint/lol-watch-web:s$(Get-Date -Format yyyyMMdd)-$sha"
    Invoke-RegistryDocker $registry @('login', $registry, '-u', 'nologin', '--password-stdin')
    & $docker build -t $image $watchRoot
    if ($LASTEXITCODE -ne 0) { throw "Échec de la construction de l'image." }
    Invoke-RegistryDocker $registry @('push', $image)

    $options = @{ DatabaseHost = $databaseHost; DatabasePort = $databasePort; Image = $image; WithAutoscaling = $true }
    $etape = "déploiement avec HPA de l'API"
    Write-Host 'configure-k8s.ps1 -WithAutoscaling'
    & "$PSScriptRoot\configure-k8s.ps1" @options
    Wait-WatchDeployment
    $etape = 'installation de la supervision'
    Write-Host 'install-monitoring.ps1'
    # La seconde configuration redémarre déjà Caddy et renouvelle ses certificats éphémères.
    & "$PSScriptRoot\install-monitoring.ps1" -DeferCaddyRestart
    $etape = 'activation du HPA vidéo'
    Write-Host 'configure-k8s.ps1 -WithAutoscaling -WithVideoAutoscaling'
    & "$PSScriptRoot\configure-k8s.ps1" @options -WithVideoAutoscaling
    Wait-WatchDeployment
    $etape = 'contrôle HTTPS'
    $domains = Get-WatchDomains
    $site = Wait-WatchSite $domains.APP_DOMAIN
    $etape = 'renouvellement du code invité'
    Write-Host 'access-code.ps1 -Heures 4'
    $expires = & "$PSScriptRoot\access-code.ps1" -Heures 4 -PassThru
    Write-Host 'Transmettre le code invité par un canal privé dans les 120 secondes.'
    if ($generated) {
        $etape = 'copie du jeton administrateur'
        $null = Read-Host "Une fois le code invité transmis, appuyer sur Entrée pour le remplacer par ADMIN_TOKEN"
        $LoLWatchSecrets.ADMIN_TOKEN | Copy-WatchSecret
        Write-Host "ADMIN_TOKEN copié pour 120 secondes. Le coller dans l'administration et le garder privé."
    }
    Write-Host "Site : $site"
    Show-WatchMonitoring $domains
    Write-Host ("Expiration du code invité à {0:HH:mm} (heure locale)." -f $expires.ToLocalTime())
    Write-Host 'Fin de séance : terminer-seance.cmd'
    $creationLancee = $false
}
catch {
    Write-Host "Échec à l'étape $etape. $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally {
    $LoLWatchSecrets.Clear()
    if ($creationLancee) {
        Write-Host 'Des ressources peuvent être facturées. Pour les supprimer, lancer terminer-seance.cmd.' -ForegroundColor Red
    }
}
