. "$PSScriptRoot\Common.ps1"
. "$PSScriptRoot\Prerequisites.ps1"
. "$PSScriptRoot\Secrets.ps1"
. "$PSScriptRoot\LocalStack.ps1"
. "$PSScriptRoot\Lifecycle.ps1"

function Start-AgentConsole {
    param([string]$Lockfile)
    if ([IO.File]::Exists($AgentRecord)) { [IO.File]::Delete($AgentRecord) }
    $arguments = '-NoProfile -ExecutionPolicy Bypass -File "{0}\AgentConsole.ps1" -Lockfile "{1}"' -f $PSScriptRoot, $Lockfile
    $console = Start-Process -FilePath "$PSHOME\powershell.exe" -ArgumentList $arguments -WindowStyle Normal -PassThru
    try {
        for ($count = 0; $count -lt 100; $count++) {
            if ($console.HasExited) { break }
            if ([IO.File]::Exists($AgentRecord)) { return }
            Start-Sleep -Milliseconds 200
        }
        throw 'Démarrage non confirmé. Vérifiez la fenêtre de l''agent et Smart App Control. Lancez 3-Arreter.cmd avant de recommencer.'
    }
    finally { $console.Dispose() }
}

function Request-AdminCopy {
    Write-Host "Appuyer sur C pour copier le jeton d'administration dans le presse-papiers (effacé après 60 s). Toute autre touche ignore la copie."
    if ([Console]::ReadKey($true).Key -ne 'C') { return }
    $copyId = [Guid]::NewGuid()
    $ready = [Threading.EventWaitHandle]::new($false, 'ManualReset', "Local\LoLWatch-$copyId")
    try {
        $arguments = '-NoProfile -STA -ExecutionPolicy Bypass -File "{0}\Copy-Admin.ps1" -CopyId {1}' -f $PSScriptRoot, $copyId
        Start-Process -FilePath "$PSHOME\powershell.exe" -ArgumentList $arguments -WindowStyle Hidden
        if (-not $ready.WaitOne(8000)) { throw 'Copie non confirmée. Vérifiez le presse-papiers et relancez après arrêt.' }
        Write-Host "Collez maintenant dans Clé d'accès administrateur sur le PC, puis choisissez Se connecter. Refusez la sauvegarde du navigateur."
    }
    finally { $ready.Dispose() }
}

$mutex = $null
try {
    $mutex = Enter-Launcher
    if (-not [IO.File]::Exists($AgentDll)) { throw 'Agent absent. Lancez 1-Installer.cmd.' }
    if (Get-RecordedAgent) { throw 'Agent déjà ouvert. Utilisez Arrêter sur le site puis 3-Arreter.cmd avant de changer de mode.' }
    $null = Get-DotnetSdk
    $address = Get-LanAddress
    $site = "http://$($address):5080"
    Write-Host "Site sur $site. Utilisez exclusivement un réseau privé de confiance (HTTP)."
    do { $mode = Read-Host '1 - Partie réelle avec un ami EUW, 2 - Diffusion de test sans LoL' }
    until ($mode -in '1','2')
    $testMode = $mode -eq '2'
    $lockfile = $DefaultLockfile
    $riotKey = ''
    if (-not $testMode) {
        $lockfile = Get-LeaguePath
        if (-not [IO.File]::Exists($lockfile)) {
            Write-Host 'Ouvrez League of Legends et connectez-vous jusqu''à l''accueil.'
            $lockfile = Get-LeaguePath -Prompt
        }
        if (-not [IO.File]::Exists($lockfile)) { throw 'Lockfile absent. Ouvrez LoL et vérifiez le chemin puis relancez 2-Demarrer.cmd.' }
        $riotKey = Read-RiotKey
    }
    $variables = New-ComposeEnvironment $address (Read-WatchTokens) $testMode $riotKey
    Write-Host 'Démarrage du site et de MediaMTX...'
    try { Invoke-LocalCompose Start $variables }
    finally { $variables.Clear(); $riotKey = $null }
    Wait-LocalStack $address $testMode
    Write-Host "[OK] Site et relais accessibles. Ouvrez OBS, profil et scène LoL Watch."
    try { Start-Process -FilePath $site }
    catch { Write-Host "Ouvrez manuellement $site dans votre navigateur." }
    Write-Host 'Dans la nouvelle fenêtre, saisissez le mot de passe OBS > Outils > Paramètres du serveur WebSocket.'
    Start-AgentConsole $lockfile
    Write-Host 'Laissez la fenêtre de l''agent ouverte et revenez ici pour vous connecter au site.'
    if ($testMode) {
        Write-Host 'Après connexion, choisissez Ouvrir la fenêtre de test. Capturez cette fenêtre dans OBS, puis cliquez sur Tester la diffusion.'
    }
    else {
        Write-Host 'Activez la Capture de jeu dans OBS. Attendez environ 3 minutes de partie, saisissez le Riot ID de votre ami (Pseudo#TAG), puis cliquez sur Observer.'
    }
    Write-Host 'En diffusion, scannez le QR sur le même Wi-Fi. Vérifiez image et son. Cliquez sur Arrêter, attendez Terminée puis lancez 3-Arreter.cmd.'
    $mutex.ReleaseMutex()
    $mutex.Dispose()
    $mutex = $null
    Request-AdminCopy
}
catch { Write-LauncherError $_; exit 1 }
finally { if ($mutex) { $mutex.ReleaseMutex(); $mutex.Dispose() } }
