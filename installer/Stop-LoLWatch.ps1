. "$PSScriptRoot\Common.ps1"
. "$PSScriptRoot\LocalStack.ps1"
. "$PSScriptRoot\Lifecycle.ps1"

$mutex = $null
try {
    $mutex = Enter-Launcher
    Write-Host 'Utilisez d''abord Arrêter sur le site et attendez la fin de la diffusion. Ce lanceur ne ferme ni OBS ni le jeu.'
    if (Get-RecordedAgent) {
        $null = Read-Host 'Appuyez sur Entrée une fois la diffusion arrêtée (Ctrl+C pour annuler)'
    }
    Stop-LocalStack
}
catch { Write-LauncherError $_; exit 1 }
finally { if ($mutex) { $mutex.ReleaseMutex(); $mutex.Dispose() } }
