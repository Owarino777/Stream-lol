. "$PSScriptRoot\Common.ps1"
. "$PSScriptRoot\LocalStack.ps1"
. "$PSScriptRoot\Lifecycle.ps1"

function Remove-InstallationDirectory {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return }
    $resolved = (Resolve-Path -LiteralPath $Path).ProviderPath
    $allowed = @(
        [IO.Path]::Combine($ProjectRoot, 'installer', '.build')
        [IO.Path]::Combine([Environment]::GetFolderPath('LocalApplicationData'), 'LoLWatch')
    )
    if ($resolved -notin $allowed -or $resolved -ne $Path -or
        ((Get-Item -LiteralPath $resolved -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Dossier de suppression inattendu ou lien symbolique. Aucune suppression de ce dossier.'
    }
    # Directory.Delete does not traverse directory junctions inside the tree.
    try { [IO.Directory]::Delete($resolved, $true) }
    catch { throw "Suppression incomplète dans $resolved. Fermez les fichiers ouverts et relancez 4-Desinstaller.cmd." }
}

$mutex = $null
try {
    $mutex = Enter-Launcher
    Write-Host 'Utilisez Arrêter sur le site et attendez la fin de la diffusion avant de continuer.'
    Write-Host 'Suppression définitive de la pile lolwatch-local, des sessions, de l''image web, des règles créées et des dossiers suivants :'
    Write-Host $BuildDir
    Write-Host $StateDir
    if ((Read-Host 'Tapez OUI pour confirmer la désinstallation') -cne 'OUI') {
        Write-Host 'Désinstallation annulée.'
        exit 0
    }
    Stop-LocalStack -Uninstall
    Update-WatchFirewall Remove
    Remove-InstallationDirectory $BuildDir
    Remove-InstallationDirectory $StateDir
    Write-Host 'Désinstallation terminée. OBS, League of Legends et Docker Desktop sont conservés.'
}
catch { Write-LauncherError $_; exit 1 }
finally { if ($mutex) { $mutex.ReleaseMutex(); $mutex.Dispose() } }
