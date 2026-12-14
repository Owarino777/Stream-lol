param([switch]$CheckOnly)
. "$PSScriptRoot\Common.ps1"
. "$PSScriptRoot\Prerequisites.ps1"
. "$PSScriptRoot\Secrets.ps1"
. "$PSScriptRoot\LocalStack.ps1"
. "$PSScriptRoot\Lifecycle.ps1"

$mutex = $null
try {
    $lockfile = Get-LeaguePath
    if (-not $CheckOnly) {
        $mutex = Enter-Launcher
        if (Get-RecordedAgent) { throw 'Arrêtez la diffusion puis lancez 3-Arreter.cmd avant de réinstaller.' }
        if (-not (Test-LeagueInstallation $lockfile)) {
            Write-Host 'LoL est facultatif pour la diffusion de test. Laissez le chemin proposé pour continuer sans LoL.'
            $lockfile = Get-LeaguePath -Prompt
        }
    }
    $checks = Test-Prerequisites $lockfile
    if ($CheckOnly) {
        if (-not $checks.Ready) { exit 1 }
        exit 0
    }
    if (-not $checks.Ready) { throw 'Corrigez les prérequis puis relancez 1-Installer.cmd. LoL reste facultatif pour le test.' }

    Write-Host 'Construction du site dans Docker. Le premier téléchargement peut prendre plusieurs minutes.'
    Invoke-LocalCompose Build
    Write-Host 'Compilation de l''agent Windows en Release...'
    try {
        Invoke-LocalTool $checks.Sdk.Path 'build src/LoLWatch.Agent -c Release -p:UseAppHost=false -m:1 --artifacts-path installer/.build -p:RestoreLockedMode=true -p:UseSharedCompilation=false -nodeReuse:false' -TimeoutSeconds 600
        if (-not [IO.File]::Exists($AgentDll)) { throw 'DLL manquante.' }
    }
    catch { throw 'Compilation impossible. Vérifiez le SDK, les droits du dossier extrait, Smart App Control et les fichiers du dépôt.' }

    $null = [IO.Directory]::CreateDirectory($StateDir)
    Initialize-WatchTokens
    [IO.File]::WriteAllText($LeaguePathFile, $lockfile)
    Write-Host '[OK] Jetons chiffrés pour ce compte Windows.'
    Write-Host 'Le téléphone a besoin de TCP 5080, 8889 et 8189 et UDP 8189. Profil Privé et sous-réseau local uniquement.'
    if ((Read-Host 'Autoriser ces ports dans le pare-feu Windows (demande administrateur) ? [O/N]') -eq 'O') {
        try { Update-WatchFirewall Add }
        catch {
            Write-Host '[À FAIRE] Pare-feu non confirmé. Le téléphone peut être bloqué. Relancez 1-Installer.cmd pour autoriser les ports.' -ForegroundColor Yellow
        }
    }
    else { Write-Host 'Pare-feu inchangé. Si le téléphone est bloqué, relancez ce lanceur et acceptez la demande.' }
    Write-Host 'Installation terminée. Lancer 2-Demarrer.cmd'
}
catch { Write-LauncherError $_; exit 1 }
finally { if ($mutex) { $mutex.ReleaseMutex(); $mutex.Dispose() } }
