param(
    [Parameter(Mandatory)][ValidateSet('Add','Remove')][string]$Action,
    [Parameter(Mandatory)][Guid]$InstallationId
)
# Only this script is run elevated. No paths, ports or arbitrary commands from the caller.
$ErrorActionPreference = 'Stop'
$group = 'LoL Watch - installation locale'
try {
    foreach ($protocol in 'TCP','UDP') {
        $name = "LoLWatch-$InstallationId-$protocol"
        $rule = Get-NetFirewallRule -Name "$name*" -PolicyStore PersistentStore | Where-Object Name -eq $name
        if ($rule -and $rule.Group -ne $group) { exit 1 }
        if ($Action -eq 'Remove') {
            if ($rule) { Remove-NetFirewallRule -Name $name -PolicyStore PersistentStore }
        }
        elseif (-not $rule) {
            $ports = if ($protocol -eq 'TCP') { 5080,8889,8189 } else { 8189 }
            $null = New-NetFirewallRule -Name $name -DisplayName "LoL Watch local ($protocol)" -Group $group -PolicyStore PersistentStore -Direction Inbound -Action Allow -Profile Private -RemoteAddress LocalSubnet -Protocol $protocol -LocalPort $ports
        }
    }
}
catch { exit 1 }
exit 0
