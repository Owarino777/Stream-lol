# Helm 3 dans Docker. Sans bloc param pour laisser toutes les options a Helm.
$HelmArguments = @($args)
if ($HelmArguments.Count -eq 0) { throw 'Indiquer une commande Helm, par exemple list -n monitoring.' }
$ErrorActionPreference = 'Stop'
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$root = Split-Path -Parent $(if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path })
$kubeconfig = Join-Path $root '.tools/kubeconfig-lol.yaml'
$monitoring = Join-Path $root 'k8s/monitoring'
if (-not (Test-Path -LiteralPath $kubeconfig -PathType Leaf)) {
    throw "Kubeconfig absent. Enregistrer celui du cluster Kapsule sous $kubeconfig."
}
$image = 'alpine/helm:3.22.2'
# Le conteneur est jetable. Les deux volumes conservent les depots et leurs index.
$interactive = if ($MyInvocation.ExpectingInput) { @('--interactive') } else { @() }
$dockerArguments = @('run', '--rm') + $interactive + @('--pull', 'missing',
    '--mount', "type=bind,source=$kubeconfig,target=/kube/config,readonly",
    '--mount', "type=bind,source=$monitoring,target=/monitoring,readonly",
    '--mount', 'type=volume,source=lol-watch-helm-cache,target=/root/.cache/helm',
    '--mount', 'type=volume,source=lol-watch-helm-config,target=/root/.config/helm',
    '--env', 'KUBECONFIG=/kube/config', $image) + $HelmArguments
if ($MyInvocation.ExpectingInput) {
    $input | & docker @dockerArguments
}
else {
    & docker @dockerArguments
}
exit $LASTEXITCODE
