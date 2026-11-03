param(
    [Parameter(Mandatory = $true)][string]$HostAddress,
    [string]$IdentityFile
)
$ErrorActionPreference = 'Stop'
$parsedAddress = $null
if (-not [System.Net.IPAddress]::TryParse($HostAddress, [ref]$parsedAddress) -or
    $parsedAddress.AddressFamily -ne [System.Net.Sockets.AddressFamily]::InterNetwork) {
    throw 'Indiquer uniquement l adresse IPv4 publique fournie par Terraform.'
}
$values = @()
foreach ($secretName in @('RIOT_API_KEY','ADMIN_TOKEN','AGENT_TOKEN','MEDIAMTX_PUBLISH_TOKEN')) {
    $secret = Read-Host "$secretName (saisie masquee)" -AsSecureString
    $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)
    try {
        $plainValue = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
        if ($plainValue -notmatch '^[A-Za-z0-9_-]{16,256}$') {
            throw 'Utiliser 16 a 256 lettres, chiffres, tirets ou underscores pour les cles cloud.'
        }
        $values += "$secretName=$plainValue"
    }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer) }
}
$sshArguments = @('-o','StrictHostKeyChecking=ask')
if ($IdentityFile) { $sshArguments += @('-i',(Resolve-Path -LiteralPath $IdentityFile).Path) }
$remoteScript = @'
umask 077
tr -d '\r' > /opt/lol-watch/.env.secrets.new
if [ "$(grep -Ec '^(RIOT_API_KEY|ADMIN_TOKEN|AGENT_TOKEN|MEDIAMTX_PUBLISH_TOKEN)=[A-Za-z0-9_-]{16,256}$' /opt/lol-watch/.env.secrets.new)" -ne 4 ]; then
  exit 1
fi
mv -f /opt/lol-watch/.env.secrets.new /opt/lol-watch/.env.secrets
sudo systemctl restart lol-watch.service
'@
$sshArguments += @("deployer@$($parsedAddress.ToString())", $remoteScript)
# Values travel on encrypted SSH stdin, not in command arguments, files or Terraform state.
($values -join "`n") + "`n" | & ssh.exe @sshArguments
if ($LASTEXITCODE -ne 0) { throw 'Configuration distante interrompue. Verifier la connexion SSH et les journaux du service.' }
