param(
    [ValidatePattern('\A(?-i:[a-z0-9]{1,8})\z')][string]$Domaine,
    [switch]$AccepterCoupure,
    [switch]$Simulation,
    [switch]$MediaMTXModifieSimulation,
    [switch]$ApiModifieeSimulation,
    [switch]$CaddyModifieSimulation,
    [switch]$SupervisionModifieeSimulation,
    [switch]$SansHpaSimulation,
    [switch]$SansAnnotationSimulation,
    [switch]$SansDiffusionSimulation,
    [switch]$DiffusionPendantBuildSimulation,
    [switch]$EchecHttpsSimulation,
    [switch]$EchecSessionsSimulation
)
$ErrorActionPreference = 'Stop'
if (-not $Simulation -and ($PSBoundParameters.Keys | Where-Object { $_ -ne 'Simulation' -and $_ -like '*Simulation' })) {
    throw 'Les options de simulation nécessitent -Simulation.'
}
. "$PSScriptRoot/deploiement.ps1"
$etape = 'prérequis de mise à jour'
try {
    $dockerEndpoint = Test-WatchPrerequisites -UpdateExisting
    $tag = Get-WatchImageTag
    if ($Simulation) { Initialize-SimulatedDeployment $tag }
    $etape = 'contrôle des diffusions, publication et application des manifestes'
    $siteOptions = @{}
    if ($Domaine) { $siteOptions.Domaine = $Domaine }
    $resources = @(& "$PSScriptRoot/configure-k8s.ps1" @siteOptions -ImageTag $tag -AccepterCoupure:$AccepterCoupure -BeforeApply {
        param($Registry, $Image)
        Publish-WatchImage $Registry $Image -FromCommit
    })
    $etape = 'mise à jour de la supervision'
    & "$PSScriptRoot/install-monitoring.ps1" -UpdateExisting
    $etape = 'attente des composants redéployés'
    Wait-WatchDeployment -Resources $resources
    $etape = 'contrôle HTTPS'
    $site = Wait-WatchSite (Get-WatchDomains).APP_DOMAIN
    Write-Host "Mise à jour terminée. Site : $site"
    if ($Domaine) {
        $renew = if ((Get-WatchPlatform) -eq 'Windows') { '.\scripts\access-code.ps1' } else { 'pwsh -NoProfile -File ./scripts/access-code.ps1' }
        Write-Host "Jetons et échéance inchangés. Si l'adresse a changé, renouveler le code avec $renew puis rouvrir le lanceur avec un nouveau code."
    }
    else { Write-Host 'Code invité, échéance et jetons des lanceurs inchangés.' }
}
catch {
    Write-Host "Échec à l'étape $etape. $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally { $LoLWatchSecrets.Clear() }
