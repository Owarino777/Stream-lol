function Update-WatchFirewall {
    param([ValidateSet('Add','Remove')][string]$Action)
    $existing = [IO.File]::Exists($FirewallRecord)
    if ($existing) { $id = [Guid]::Parse([IO.File]::ReadAllText($FirewallRecord)) }
    elseif ($Action -eq 'Remove') { return }
    else {
        $id = [Guid]::NewGuid()
        [IO.File]::WriteAllText($FirewallRecord, $id.ToString())
    }

    $arguments = '-NoProfile -ExecutionPolicy Bypass -File "{0}\Firewall.ps1" -Action {1} -InstallationId {2}' -f $PSScriptRoot, $Action, $id
    try {
        $helper = Start-Process -FilePath "$PSHOME\powershell.exe" -Verb RunAs -WindowStyle Hidden -ArgumentList $arguments -PassThru -Wait
    }
    catch {
        if (-not $existing) { [IO.File]::Delete($FirewallRecord) }
        throw 'Élévation refusée ou indisponible. Relancez ce lanceur pour autoriser la modification du pare-feu.'
    }
    if ($helper.ExitCode -ne 0) { throw 'Échec du pare-feu. Vérifiez les droits administrateur et relancez ce lanceur.' }
    if ($Action -eq 'Remove') { [IO.File]::Delete($FirewallRecord) }
    Write-Host '[OK] Pare-feu mis à jour.'
}

function New-AgentProcessInfo {
    param([string]$Dotnet, [string]$Lockfile, [hashtable]$Tokens)
    $arguments = '"{0}" --server http://127.0.0.1:5080 --lockfile "{1}"' -f $AgentDll, $Lockfile
    return New-LocalProcessInfo $Dotnet $arguments @{
        AGENT_TOKEN = $Tokens.AGENT_TOKEN
        MEDIAMTX_PUBLISH_TOKEN = $Tokens.MEDIAMTX_PUBLISH_TOKEN
    }
}

function Test-AgentCommand {
    param([string]$Executable, [string]$CommandLine, [string]$Arguments)
    $prefix = '"{0}" --server http://127.0.0.1:5080 --lockfile "' -f $AgentDll
    if ([IO.Path]::GetFileName($Executable) -ne 'dotnet.exe' -or
        -not $Arguments.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { return $false }
    return $CommandLine -eq ('"{0}" {1}' -f $Executable, $Arguments) -or
        ($Executable -notmatch '\s' -and $CommandLine -eq "$Executable $Arguments")
}

function Get-RecordedAgent {
    if (-not [IO.File]::Exists($AgentRecord)) { return }
    try {
        $record = [IO.File]::ReadAllText($AgentRecord) | ConvertFrom-Json
        if ([int]$record.id -le 0) { throw 'PID invalide.' }
        $process = Get-Process -Id ([int]$record.id) -ErrorAction SilentlyContinue
        if (-not $process) { return }
        # Keep a handle to the original process throughout the identity checks and stop.
        $null = $process.Handle
        if ($process.StartTime.ToUniversalTime().Ticks.ToString() -cne $record.started) {
            $process.Dispose()
            Write-Host 'Identifiant déjà réutilisé par Windows. Cet autre processus est conservé.'
            return
        }
        $details = Get-CimInstance Win32_Process -Filter "ProcessId=$($process.Id)" -OperationTimeoutSec 5
        if ($process.Path -ne $record.executable -or $process.HasExited -or
            -not (Test-AgentCommand $process.Path $details.CommandLine $record.arguments)) {
            throw 'Identité non confirmée.'
        }
        return $process
    }
    catch {
        throw 'Agent non identifiable. Utilisez Arrêter sur le site puis Ctrl+C dans sa fenêtre. Relancez depuis le dossier initial. Aucun processus arrêté.'
    }
}

function Stop-LocalStack {
    param([switch]$Uninstall)
    $process = Get-RecordedAgent
    if ($process) {
        try {
            if (-not $process.HasExited) { $process.Kill() }
            if (-not $process.WaitForExit(5000)) { throw 'Arrêt non confirmé. Fermez la fenêtre de cet agent puis réessayez.' }
            Write-Host '[OK] Agent local arrêté.'
        }
        finally { $process.Dispose() }
    }
    if ([IO.File]::Exists($AgentRecord)) { [IO.File]::Delete($AgentRecord) }
    Write-Host 'Dans OBS, vérifiez que le flux est arrêté et videz le jeton de publication WHIP du profil LoL Watch si nécessaire.'
    if ($Uninstall) { Invoke-LocalCompose Uninstall }
    else { Invoke-LocalCompose Stop }
    Write-Host '[OK] Site et relais locaux arrêtés.'
}

function Enter-Launcher {
    # Serialize double-clicks without leaving a stale lock after a console is closed.
    $mutex = New-Object Threading.Mutex($false, 'Local\LoLWatch-Launcher')
    try {
        if (-not $mutex.WaitOne(0)) { throw 'Un autre lanceur est en cours. Attendez sa fin.' }
    }
    catch [Threading.AbandonedMutexException] { }
    return $mutex
}
