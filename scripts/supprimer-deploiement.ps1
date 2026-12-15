param(
    [switch]$Simulation,
    [ValidateSet('O','N')][string]$ReponseSimulation = 'O',
    [switch]$ClusterAbsentSimulation,
    [switch]$StateNonVideSimulation
)
$ErrorActionPreference = 'Stop'
if (-not $Simulation -and $PSBoundParameters.Count) { throw 'Les options de simulation nécessitent -Simulation.' }
. "$PSScriptRoot/deploiement.ps1"
$etape = 'prérequis'
try {
    $dockerEndpoint = Test-WatchPrerequisites
    Read-WatchInfrastructure
    $etape = 'initialisation Terraform'
    Invoke-WatchTerraform init -input=false
    $state = Get-WatchState
    $endpoint = $state.outputs.registry_endpoint.value
    if (-not $endpoint) {
        $registryResource = $state.resources | Where-Object { $_.type -eq 'scaleway_registry_namespace' -and $_.name -eq 'images' }
        $endpoint = $registryResource.instances.attributes.endpoint
    }
    $registry = $null
    if ($endpoint) {
        try { $registry = Get-WatchRegistry $endpoint }
        catch { Write-Warning 'Registre non reconnu. Déconnexion automatique ignorée.' }
    }
    $etape = 'retrait de la supervision'
    $reachable = $false
    # Utiliser uniquement le cluster de ce state, jamais un contexte résiduel.
    try {
        if (Export-WatchKubeconfig $state) {
            & $kubectl get --raw=/readyz --request-timeout=10s 2>$null | Out-Null
            $reachable = $LASTEXITCODE -eq 0
        }
    }
    catch { $reachable = $false }
    if ($reachable) {
        Write-Host 'install-monitoring.ps1 -Uninstall'
        try { & "$PSScriptRoot/install-monitoring.ps1" -Uninstall }
        catch { Write-Warning "Retrait de la supervision incomplet. Vérifier le Secret lol/prometheus-auth et les volumes Helm locaux. $($_.Exception.Message)" }
    }
    else { Write-Warning 'Cluster absent ou inaccessible. Poursuite de la suppression avec le state Terraform.' }
    $state = $null

    $etape = 'plan de suppression'
    Invoke-WatchTerraform plan -destroy '-out=suppression.tfplan'
    Invoke-WatchTerraform show suppression.tfplan
    if ((Read-Host 'Supprimer le déploiement ? (O/N)') -ne 'O') {
        Write-Warning 'Suppression Terraform annulée. La supervision a pu être retirée. Ressources potentiellement facturées.'
        return
    }
    # Après confirmation seulement. Le sidecar ne possède aucun droit de création.
    if ($reachable) {
        try {
            Invoke-WatchKubectl delete secret caddy-storage -n lol --ignore-not-found --timeout=20s --request-timeout=25s -o name
        }
        catch { Write-Warning 'Retrait de lol/caddy-storage non confirmé. Vérifier la destruction complète du cluster.' }
    }
    $etape = 'suppression Terraform'
    Invoke-WatchTerraform apply suppression.tfplan
    $etape = 'contrôle du state'
    $remaining = @(Invoke-WatchTerraform state list | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
    if ($remaining.Count) {
        throw "State non vide. Ressources restantes : $($remaining -join ', '). Nettoyage local suspendu."
    }
    Write-Host 'State Terraform vide.'
    $etape = 'nettoyage local'
    $failures = @()
    foreach ($path in $kubeconfig, "$modulePath/creation.tfplan", "$modulePath/suppression.tfplan", "$modulePath/terraform.tfstate.backup") {
        try {
            if ($LoLWatchSimulation) { Write-Host "[Simulation] Effacement de $(Split-Path -Leaf $path)" }
            elseif (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path -Force }
        }
        catch { $failures += Split-Path -Leaf $path }
    }
    if ($registry) {
        try { Invoke-RegistryDocker $registry @('logout', $registry) }
        catch { $failures += 'docker logout' }
    }
    if ($failures.Count) { throw "Nettoyage incomplet : $($failures -join ', ')." }
    Write-Host 'Déploiement terminé.'
}
catch {
    Write-Host "Échec à l'étape $etape. $($_.Exception.Message)" -ForegroundColor Red
    Write-Host "Vérifier les ressources et relancer $(Get-WatchLauncher supprimer)." -ForegroundColor Red
    exit 1
}
finally { $LoLWatchSecrets.Clear() }
