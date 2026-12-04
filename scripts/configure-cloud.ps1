<#
Sends the four application secrets to the VM created by Terraform and starts the service.

- Secrets are typed in masked prompts, travel on the encrypted SSH standard input and are written
  only on the VM, in /opt/lol-watch/.env.secrets (mode 600, deleted with the VM disk).
- They never appear in command arguments, PowerShell history, local files or the Terraform state.
- SSH must not ask any question while secrets are on its input: accept the server fingerprint
  beforehand (first command of the procedure), the key passphrase is read from the console.
#>
param(
    [Parameter(Mandatory = $true)][string]$HostAddress,
    [string]$IdentityFile
)
$ErrorActionPreference = 'Stop'
# Windows PowerShell 5.1 leaves $PSScriptRoot empty in parameter defaults: resolve the key here.
if (-not $IdentityFile) {
    $scriptDirectory = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
    $IdentityFile = Join-Path (Split-Path -Parent $scriptDirectory) '.tools\ssh\lol-watch'
}
$parsedAddress = $null
if (-not [System.Net.IPAddress]::TryParse($HostAddress, [ref]$parsedAddress) -or
    $parsedAddress.AddressFamily -ne [System.Net.Sockets.AddressFamily]::InterNetwork) {
    throw 'Indiquer uniquement l adresse IPv4 publique fournie par Terraform.'
}
$identity = (Resolve-Path -LiteralPath $IdentityFile).Path

$values = [System.Collections.Generic.List[string]]::new()
foreach ($secretName in @('RIOT_API_KEY', 'ADMIN_TOKEN', 'AGENT_TOKEN', 'MEDIAMTX_PUBLISH_TOKEN')) {
    $secret = Read-Host "$secretName (saisie masquee)" -AsSecureString
    $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)
    try {
        $plainValue = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
        if ($plainValue -notmatch '^[A-Za-z0-9_-]{16,256}$') {
            throw "$secretName : utiliser 16 a 256 lettres, chiffres, tirets ou underscores."
        }
        $values.Add("$secretName=$plainValue")
    }
    finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
        $secret.Dispose()
        $plainValue = $null
    }
}
$tokens = @($values | ForEach-Object { $_.Split('=', 2)[1] } | Select-Object -Skip 1)
if (@($tokens | Select-Object -Unique).Count -ne 3) { throw 'ADMIN_TOKEN, AGENT_TOKEN et MEDIAMTX_PUBLISH_TOKEN doivent etre differents.' }
$tokens = $null

# Single line, no double quote: Windows PowerShell 5.1 does not escape them for native programs.
# Empty lines are dropped (PowerShell appends CRLF to piped input). The file is kept only if it
# holds exactly the four expected lines; otherwise it is removed.
$remoteScript = @(
    'umask 077',
    'f=/opt/lol-watch/.env.secrets.new',
    "tr -d '\r' | grep -v '^`$' > `$f",
    "n=`$(grep -Ec '^(RIOT_API_KEY|ADMIN_TOKEN|AGENT_TOKEN|MEDIAMTX_PUBLISH_TOKEN)=[A-Za-z0-9_-]{16,}`$' `$f)",
    'l=$(wc -l < $f)',
    'if [ $n -eq 4 ] && [ $l -eq 4 ]; then mv -f $f /opt/lol-watch/.env.secrets && sudo systemctl restart lol-watch.service; else rm -f $f; echo Secrets refuses par la VM >&2; exit 1; fi'
) -join '; '

$sshArguments = @(
    '-i', $identity,
    '-o', 'StrictHostKeyChecking=yes',
    '-o', 'PasswordAuthentication=no',
    '-o', 'KbdInteractiveAuthentication=no',
    "deployer@$($parsedAddress.ToString())",
    $remoteScript
)
$payload = ($values -join "`n") + "`n"
$values.Clear()
try {
    $payload | & ssh.exe @sshArguments
    $code = $LASTEXITCODE
}
finally {
    $payload = $null
    [GC]::Collect()
}
if ($code -ne 0) {
    throw 'Configuration distante interrompue. Verifier l empreinte SSH (premiere connexion), puis sudo journalctl -u lol-watch sur la VM.'
}
Write-Host 'Secrets transmis. Service lol-watch redemarre.'
