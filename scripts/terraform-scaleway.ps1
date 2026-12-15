<#
Runs Terraform for the VM (default), Serverless or Kapsule inside Docker,
because Smart App Control blocks the Windows provider binary.

Secrets handling:
- Scaleway keys (and the app secrets for a Serverless phase 2 plan) are typed in masked prompts.
- They travel on the container's standard input, never in command arguments, Docker environment
  (not visible with docker inspect), files or PowerShell history.
- The script restricts commands and requires a reviewed plan file for apply, so Terraform
  never asks a question on standard input.

Create, inspect and remove the VM:
  .\scripts\terraform-scaleway.ps1 init
  .\scripts\terraform-scaleway.ps1 fmt
  .\scripts\terraform-scaleway.ps1 validate
  .\scripts\terraform-scaleway.ps1 plan -out=creation.tfplan
  .\scripts\terraform-scaleway.ps1 apply creation.tfplan
  .\scripts\terraform-scaleway.ps1 output
  .\scripts\terraform-scaleway.ps1 plan                      # attendu : No changes
  .\scripts\terraform-scaleway.ps1 plan -destroy -out=suppression.tfplan
  .\scripts\terraform-scaleway.ps1 show suppression.tfplan
  .\scripts\terraform-scaleway.ps1 apply suppression.tfplan
  .\scripts\terraform-scaleway.ps1 state list                # attendu : liste vide
Serverless variant: add -Module serverless (and -WithAppSecrets for a phase 2 plan).
Kubernetes cluster: add -Module kapsule. plan and apply then also ask for the
PostgreSQL password: an ephemeral variable, written neither to the state nor to the plan file.
#>
param(
    [ValidateSet('vm', 'serverless', 'kapsule')]
    [string]$Module = 'vm',
    [switch]$WithAppSecrets,
    [Parameter(Mandatory = $true, Position = 0, ValueFromRemainingArguments = $true)]
    [string[]]$TerraformArguments
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/deploiement-tools.ps1"
$root = Split-Path -Parent $PSScriptRoot
$command = $TerraformArguments[0]
$arguments = @()
# Typed in a terminal, PowerShell splits -out=creation.tfplan into "-out=creation" and ".tfplan":
# glue such a fragment back to the option it belongs to.
foreach ($argument in @($TerraformArguments | Select-Object -Skip 1)) {
    if ($arguments.Count -gt 0 -and $argument.StartsWith('.') -and $arguments[-1] -match '^-[a-z-]+=') {
        $arguments[-1] = $arguments[-1] + $argument
    }
    else { $arguments += $argument }
}

$allowed = @('init', 'fmt', 'validate', 'test', 'plan', 'show', 'apply', 'output', 'state', 'version')
if ($command -notin $allowed) {
    throw "Commande non prise en charge : $command. Pour supprimer : plan -destroy -out=suppression.tfplan puis apply suppression.tfplan."
}
if ($command -in @('show', 'apply') -and ($arguments.Count -ne 1 -or $arguments[0] -notmatch '^[A-Za-z0-9_][A-Za-z0-9_-]*\.tfplan$')) {
    throw "$command attend uniquement un nom de plan, par exemple : $command creation.tfplan"
}
if ($command -eq 'state' -and ($arguments.Count -ne 1 -or $arguments[0] -ne 'list')) {
    throw 'Seule la commande state list est prise en charge.'
}
if ($WithAppSecrets -and $Module -ne 'serverless') {
    throw 'Module VM : les secrets applicatifs passent par scripts\configure-cloud.ps1, jamais par Terraform.'
}

if ($Module -eq 'vm') {
    $moduleDirectory = Join-Path $root 'infra/scaleway'
    $workdir = '/work/infra/scaleway'
    # Only what Terraform reads: the module, the source archive and the PUBLIC SSH key.
    $mounts = @("type=bind,source=$moduleDirectory,target=$workdir")
    $archive = Join-Path $root '.tools/cloud-source.tar.gz'
    $publicKey = Join-Path $root '.tools/ssh/lol-watch.pub'
    if (Test-Path -LiteralPath $archive) { $mounts += "type=bind,source=$archive,target=/work/.tools/cloud-source.tar.gz,readonly" }
    elseif ($command -in @('plan', 'test')) { throw 'Archive absente : lancer scripts\package-cloud.ps1.' }
    if (Test-Path -LiteralPath $publicKey) { $mounts += "type=bind,source=$publicKey,target=/work/.tools/ssh/lol-watch.pub,readonly" }
    elseif ($command -eq 'plan') { throw 'Cle publique .tools\ssh\lol-watch.pub absente.' }
}
elseif ($Module -eq 'kapsule') {
    $moduleDirectory = Join-Path $root 'infra-kapsule'
    $workdir = '/work'
    $mounts = @("type=bind,source=$moduleDirectory,target=$workdir")
}
else {
    $moduleDirectory = Join-Path $root 'infra/scaleway-serverless'
    $workdir = '/work'
    $mounts = @("type=bind,source=$moduleDirectory,target=$workdir")
}
if ($command -eq 'plan' -and (Get-WatchTool Docker) -eq 'docker' -and
    -not (Test-Path -LiteralPath (Join-Path $moduleDirectory 'terraform.tfvars'))) {
    throw "Copier terraform.tfvars.example en terraform.tfvars dans $moduleDirectory et le remplir (identifiants seulement, aucune cle)."
}
foreach ($argument in $arguments) {
    if ($argument -notmatch '^[A-Za-z0-9_.=/:-]+$') { throw "Argument refuse : $argument" }
}
if ($command -in @('plan', 'apply')) { $arguments = @('-input=false') + $arguments }

$lines = @('', '', '')
if ($command -in @('plan', 'apply')) {
    $lines[0] = Read-WatchSecret SCW_ACCESS_KEY 'Access key Scaleway'
    $lines[1] = Read-WatchSecret SCW_SECRET_KEY 'Secret key Scaleway'
}
if ($Module -eq 'kapsule' -and $command -in @('plan', 'apply')) {
    # Ephemeral variable: Terraform needs it again at apply time, even with a saved plan.
    $lines[2] = Read-WatchSecret DB_PASSWORD 'Mot de passe PostgreSQL (saisie masquee)'
    Assert-WatchDatabasePassword $lines[2]
}
if ($WithAppSecrets -and $command -eq 'plan') {
    $secrets = [ordered]@{}
    foreach ($name in @('RIOT_API_KEY', 'ADMIN_TOKEN', 'AGENT_TOKEN', 'MEDIAMTX_PUBLISH_TOKEN')) {
        $secrets[$name] = Read-WatchSecret $name "$name (saisie masquee)"
    }
    $lines[2] = $secrets | ConvertTo-Json -Compress
    $secrets.Clear()
}

$dockerArguments = @('run', '--rm', '--interactive', '--pull', 'missing', '--env', 'TF_IN_AUTOMATION=1', '--workdir', $workdir)
if ($Module -eq 'kapsule') {
    # Sur Docker Engine, même l'environnement des processus du conteneur peut
    # être lu sur l'hôte. /dev/stdin est le tube de tr, aucun fichier de valeurs.
    $dockerArguments += @(Get-WatchContainerUser)
    $bootstrap = "umask 077; tr -d '\r' | terraform " + '$@'
    if ($command -in @('plan','apply')) {
        if ($lines[0] -cnotmatch '\A[A-Za-z0-9_-]+\z' -or $lines[1] -cnotmatch '\A[A-Za-z0-9-]{36}\z') {
            throw 'Format de cle Scaleway invalide.'
        }
        $lines = @(
            ('scw_access_key = "{0}"' -f $lines[0])
            ('scw_secret_key = "{0}"' -f $lines[1])
            ('db_password = "{0}"' -f $lines[2])
        )
        $arguments = @('-var-file=/dev/stdin') + $arguments
    }
}
else {
    # Contrat historique des modules VM et Serverless, dans le conteneur uniquement.
    $bootstrap = @(
        "tr -d '\r' | { IFS= read -r a",
        'IFS= read -r s',
        'IFS= read -r j',
        'case $a in ?*) SCW_ACCESS_KEY=$a; export SCW_ACCESS_KEY;; esac',
        'case $s in ?*) SCW_SECRET_KEY=$s; export SCW_SECRET_KEY;; esac',
        'case $j in ?*) TF_VAR_app_secrets=$j; export TF_VAR_app_secrets;; esac',
        'unset a s j',
        'exec terraform $@; }'
    ) -join '; '
}
foreach ($mount in $mounts) { $dockerArguments += @('--mount', $mount) }
$dockerArguments += @('--entrypoint', '/bin/sh', 'hashicorp/terraform:1.17.1', '-c', $bootstrap, 'terraform', $command) + $arguments

$payload = ($lines -join "`n") + "`n"
$lines = $null
try {
    $payload | & (Get-WatchTool Docker) @dockerArguments
    $code = $LASTEXITCODE
}
finally {
    $payload = $null
    [GC]::Collect()
}
exit $code
