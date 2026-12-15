# Windows PowerShell 5.1 ne définit pas $IsWindows ni $IsMacOS.
if ($PSVersionTable.PSEdition -eq 'Core' -and $PSVersionTable.PSVersion.Major -lt 7) {
    throw 'PowerShell 7 est nécessaire. Voir docs/DEPLOYER-DEPUIS-MAC-LINUX.md.'
}

function Get-WatchPlatform {
    if ([IO.Path]::DirectorySeparatorChar -eq '\') { return 'Windows' }
    if ($IsMacOS) { return 'MacOS' }
    if ($IsLinux) { return 'Linux' }
    throw 'Système non pris en charge.'
}

function Get-WatchApplication([string]$Name) {
    if ((Get-WatchPlatform) -eq 'Windows') { $Name += '.exe' }
    return (Get-Command $Name -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
}

function Read-WatchMaskedInput([string]$Label) {
    if (-not (Get-Variable LoLWatchSimulation -ValueOnly -ErrorAction SilentlyContinue) -and
        [Console]::IsInputRedirected) {
        throw 'Saisir les accès dans un terminal interactif, sans redirection.'
    }
    # Read-Host masque la saisie dans les deux éditions et évite l'historique de commandes.
    Read-Host $Label -AsSecureString
}

function Get-WatchLauncher([string]$Name) {
    if ((Get-WatchPlatform) -eq 'Windows') { return ".\cloud\$Name.cmd" }
    return "bash cloud/$Name.sh"
}

function Open-WatchBrowser([string]$Url) {
    if (Get-Variable LoLWatchSimulation -ValueOnly -ErrorAction SilentlyContinue) { return }
    try {
        switch (Get-WatchPlatform) {
            Windows { Start-Process -FilePath $Url; return }
            MacOS { & /usr/bin/open $Url }
            Linux { Start-Process -FilePath (Get-WatchApplication xdg-open) -ArgumentList $Url; return }
        }
        if ($LASTEXITCODE -ne 0) { throw }
    }
    catch { Write-Warning "Ouvrir dans le navigateur : $Url" }
}

# Le moteur Linux écrit sur le montage avec l'identité du conteneur. En mode
# rootless ou Docker Desktop Linux, root est déjà associé au compte du poste.
function Get-WatchContainerUser {
    if ((Get-WatchPlatform) -eq 'Windows' -or
        (Get-Variable LoLWatchSimulation -ValueOnly -ErrorAction SilentlyContinue)) { return }
    $cached = Get-Variable WatchContainerUser -ValueOnly -ErrorAction SilentlyContinue
    if ($cached) { return $cached }
    if ((Get-WatchPlatform) -eq 'Linux') {
        $engine = & docker info --format '{{.OperatingSystem}} {{json .SecurityOptions}}'
        if ($LASTEXITCODE -ne 0) { throw 'Impossible de déterminer le mode de Docker.' }
        if ($engine -match 'rootless|Docker Desktop') { return '--user', '0:0', '--env', 'HOME=/tmp' }
    }
    $uid = & id -u
    $gid = & id -g
    if ($uid -notmatch '^\d+$' -or $gid -notmatch '^\d+$') { throw 'Compte local inconnu.' }
    return '--user', ('{0}:{1}' -f $uid, $gid), '--env', 'HOME=/tmp'
}
