# Le port est publie sur la boucle locale du poste uniquement.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $(if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path })
$kubeconfig = Join-Path $root '.tools/kubeconfig-lol.yaml'
if (-not (Test-Path -LiteralPath $kubeconfig -PathType Leaf)) {
    throw "Kubeconfig absent. Enregistrer celui du cluster Kapsule sous $kubeconfig."
}
$image = 'registry.k8s.io/kubectl:v1.37.0'
Write-Host 'Grafana sur http://localhost:3000 une fois la redirection ouverte. Ctrl+C pour fermer.'
. "$PSScriptRoot/deploiement-platform.ps1"
$identity = @(Get-WatchContainerUser)
# Dans le conteneur, kubectl doit accepter les connexions du pont Docker.
& docker run --rm @identity --cpus 2 --pull missing -p 127.0.0.1:3000:3000 `
    --mount "type=bind,source=$kubeconfig,target=/kube/config,readonly" `
    --env 'KUBECONFIG=/kube/config' $image `
    port-forward --address 0.0.0.0 -n obs svc/mon-grafana 3000:80
exit $LASTEXITCODE
