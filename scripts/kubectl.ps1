<#
Runs kubectl inside Docker (Smart App Control blocks unsigned binaries on this PC).
The kubeconfig for the Kapsule cluster stays in .tools\ (ignored by Git)
and is mounted read-only. Standard input is forwarded, so manifests and secrets can be piped:
  .\scripts\kubectl.ps1 get nodes -o wide
  Get-Content k8s\api.yaml | .\scripts\kubectl.ps1 apply -n lol -f -
#>
# No param block on purpose: kubectl options such as -o, -n or -f must not be read as PowerShell parameters.
$KubectlArguments = @($args)
if ($KubectlArguments.Count -eq 0) { throw 'Indiquer une commande kubectl, par exemple : get nodes -o wide' }
$ErrorActionPreference = 'Stop'
# Manifests contain accented comments: send UTF-8 without BOM to the container.
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$root = Split-Path -Parent $(if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path })
$kubeconfig = Join-Path $root '.tools/kubeconfig-lol.yaml'
if (-not (Test-Path -LiteralPath $kubeconfig)) {
    throw "Kubeconfig absent : telecharger celui du cluster (console Scaleway > Kubernetes > cluster > Download kubeconfig) et l'enregistrer sous $kubeconfig."
}
$image = 'registry.k8s.io/kubectl:v1.37.0'
. "$PSScriptRoot/deploiement-platform.ps1"
# --interactive only when something is piped: otherwise docker would wait on the console input.
$interactive = if ($MyInvocation.ExpectingInput) { @('--interactive') } else { @() }
$dockerArguments = @('run', '--rm') + @(Get-WatchContainerUser) + $interactive + @('--pull', 'missing',
    '--mount', "type=bind,source=$kubeconfig,target=/kube/config,readonly",
    '--env', 'KUBECONFIG=/kube/config', $image) + $KubectlArguments
if ($MyInvocation.ExpectingInput) {
    $input | & docker @dockerArguments
}
else {
    & docker @dockerArguments
}
exit $LASTEXITCODE
