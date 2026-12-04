<#
Runs Terraform for infra/scaleway-serverless inside Docker (Smart App Control blocks the
Windows provider binary). Scaleway keys and, in phase 2, the app secrets are read masked and
passed through process environment variables only.

Examples:
  .\scripts\terraform-serverless.ps1 init
  .\scripts\terraform-serverless.ps1 plan
  .\scripts\terraform-serverless.ps1 apply
  .\scripts\terraform-serverless.ps1 -WithAppSecrets plan -var deploy_web=true
  .\scripts\terraform-serverless.ps1 -WithAppSecrets destroy
#>
param(
    [switch]$WithAppSecrets,
    [Parameter(Mandatory = $true, Position = 0, ValueFromRemainingArguments = $true)]
    [string[]]$TerraformArguments
)

$ErrorActionPreference = 'Stop'
$module = Join-Path (Split-Path -Parent $PSScriptRoot) 'infra\scaleway-serverless'
if (-not (Test-Path -LiteralPath (Join-Path $module 'terraform.tfvars'))) {
    throw 'Copier infra\scaleway-serverless\terraform.tfvars.example en terraform.tfvars et le remplir.'
}

function Read-MaskedValue([string]$Label) {
    $value = Read-Host $Label -AsSecureString
    try { return [System.Net.NetworkCredential]::new('', $value).Password }
    finally { $value.Dispose() }
}

$needsCloud = $TerraformArguments[0] -notin @('init', 'fmt', 'validate', 'test', 'version', 'output', 'state', 'show')
$environment = @{}
if ($needsCloud) {
    $environment.SCW_ACCESS_KEY = Read-MaskedValue 'Access key Scaleway'
    $environment.SCW_SECRET_KEY = Read-MaskedValue 'Secret key Scaleway'
    if ([string]::IsNullOrWhiteSpace($environment.SCW_ACCESS_KEY) -or [string]::IsNullOrWhiteSpace($environment.SCW_SECRET_KEY)) {
        throw 'Les deux cles API Scaleway sont necessaires.'
    }
}
if ($WithAppSecrets) {
    $secrets = [ordered]@{}
    foreach ($name in @('RIOT_API_KEY', 'ADMIN_TOKEN', 'AGENT_TOKEN', 'MEDIAMTX_PUBLISH_TOKEN')) {
        $secrets[$name] = Read-MaskedValue "$name (saisie masquee)"
    }
    $environment.TF_VAR_app_secrets = $secrets | ConvertTo-Json -Compress
}

$previous = @{}
foreach ($key in $environment.Keys) {
    $previous[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
    [Environment]::SetEnvironmentVariable($key, $environment[$key], 'Process')
}

$dockerArguments = @('run', '--rm', '--interactive', '--pull', 'missing')
if (-not [Console]::IsInputRedirected) { $dockerArguments += '--tty' }
$dockerArguments += @(
    '--mount', "type=bind,source=$module,target=/module", '--workdir', '/module',
    '--env', 'TF_IN_AUTOMATION=1')
foreach ($key in $environment.Keys) { $dockerArguments += @('--env', $key) }
$dockerArguments += @('hashicorp/terraform:1.17.1') + $TerraformArguments

try {
    & docker @dockerArguments
    exit $LASTEXITCODE
}
finally {
    foreach ($key in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($key, $previous[$key], 'Process')
    }
}
