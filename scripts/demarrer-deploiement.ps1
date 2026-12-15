param(
    [ValidatePattern('\A(?-i:[a-z0-9]{1,8})\z')][string]$Domaine,
    [switch]$Simulation,
    [ValidateSet('O','N')][string]$ReponseSimulation = 'O',
    [ValidateSet('O','N')][string]$GenerationSimulation = 'O',
    [switch]$EchecApplySimulation,
    [switch]$ClusterPresentSimulation,
    [ValidateSet('O','N')][string]$MiseAJourSimulation = $ReponseSimulation
)
$ErrorActionPreference = 'Stop'
if (-not $Simulation -and ($PSBoundParameters.Keys -like '*Simulation')) { throw 'Les options de simulation nécessitent -Simulation.' }
$siteOptions = @{}
if ($Domaine) { $siteOptions.Domaine = $Domaine }
. "$PSScriptRoot/deploiement.ps1"
$creationLancee = $false
$etape = 'prérequis'
try {
    if ($ClusterPresentSimulation -or (-not $Simulation -and (Test-Path -LiteralPath "$modulePath/terraform.tfstate"))) {
        $etape = 'détection du déploiement existant'
        if (Export-WatchKubeconfig (Get-WatchState)) {
            $app = Invoke-WatchKubectl get deployment api -n lol --ignore-not-found --request-timeout=20s -o name
            if ($app) {
                do {
                    $choice = Read-Host "Le cluster tourne déjà. Utiliser $(Get-WatchLauncher mettre-a-jour) (avec contrôle des diffusions) ? (O/N)"
                } until ($choice -in 'O','N')
                if ($choice -eq 'O') {
                    & "$PSScriptRoot/mettre-a-jour.ps1" @siteOptions -Simulation:$Simulation
                    if ($LASTEXITCODE -ne 0) { exit 1 }
                    return
                }
                Write-Warning 'Le démarrage complet coupera les diffusions et renouvellera le code invité.'
            }
        }
    }
    $etape = 'prérequis'
    Write-Host 'Durée estimée ~20 min. Coût estimé ~0,05 €/h, au maximum 0,10 €/h avec 3 workers.'
    $dockerEndpoint = Test-WatchPrerequisites -Creation
    $imageTag = Get-WatchImageTag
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
    $image = "$endpoint/lol-watch-web:$imageTag"
    Publish-WatchImage $registry $image

    $options = @{ DatabaseHost = $databaseHost; DatabasePort = $databasePort; Image = $image; WithAutoscaling = $true }
    $etape = "déploiement avec HPA de l'API"
    Write-Host 'configure-k8s.ps1 -WithAutoscaling'
    & "$PSScriptRoot/configure-k8s.ps1" @options @siteOptions
    Wait-WatchDeployment
    $etape = 'installation de la supervision'
    Write-Host 'install-monitoring.ps1'
    # La seconde configuration détecte le nouveau Secret de Caddy.
    & "$PSScriptRoot/install-monitoring.ps1" -DeferCaddyRestart
    $etape = 'activation du HPA vidéo'
    Write-Host 'configure-k8s.ps1 -WithAutoscaling -WithVideoAutoscaling'
    $apiContext = @{}
    & "$PSScriptRoot/configure-k8s.ps1" @options @siteOptions -WithVideoAutoscaling -ApiContext $apiContext
    Wait-WatchDeployment
    $etape = 'contrôle HTTPS'
    $domains = Get-WatchDomains
    $site = Wait-WatchSite $domains.APP_DOMAIN
    $etape = 'renouvellement du code invité'
    Write-Host 'access-code.ps1 -Heures 4'
    $expires = & "$PSScriptRoot/access-code.ps1" -Heures 4 -PassThru -ApiContext $apiContext
    Write-Host 'Transmettre le code invité par un canal privé dans les 120 secondes.'
    if ($generated) {
        $etape = 'copie du jeton administrateur'
        $null = Read-Host "Une fois le code invité transmis, appuyer sur Entrée pour le remplacer par ADMIN_TOKEN"
        $LoLWatchSecrets.ADMIN_TOKEN | Copy-WatchSecret
        Write-Host "ADMIN_TOKEN copié pour 120 secondes. Le coller dans l'administration et le garder privé."
    }
    Write-Host "Site : $site"
    Show-WatchMonitoring $domains
    Write-Host ("Code invité valable 4 h. Expiration à {0:HH:mm} (heure locale)." -f $expires.ToLocalTime())
    Write-Host "Pour supprimer le déploiement, lancer $(Get-WatchLauncher supprimer)."
    $creationLancee = $false
}
catch {
    Write-Host "Échec à l'étape $etape. $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally {
    $LoLWatchSecrets.Clear()
    if ($creationLancee) {
        Write-Host "Des ressources peuvent être facturées. Pour les supprimer, lancer $(Get-WatchLauncher supprimer)." -ForegroundColor Red
    }
}
