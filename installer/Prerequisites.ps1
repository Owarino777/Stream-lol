function Find-ObsStudio {
    $directories = @("$env:ProgramFiles\obs-studio")
    foreach ($key in @('HKLM:\SOFTWARE\OBS Studio', 'HKCU:\SOFTWARE\OBS Studio',
                       'HKLM:\SOFTWARE\WOW6432Node\OBS Studio')) {
        $entry = Get-Item -LiteralPath $key -ErrorAction SilentlyContinue
        if ($entry -and $entry.GetValue('')) { $directories += $entry.GetValue('') }
    }
    foreach ($directory in $directories) {
        $exe = Get-Item -LiteralPath (Join-Path $directory 'bin\64bit\obs64.exe') -ErrorAction SilentlyContinue
        if ($exe -and $exe.VersionInfo.FileMajorPart -ge 30) { return $exe.VersionInfo.FileVersion }
    }
}

function Show-AppControlState {
    try { $state = Get-ItemPropertyValue -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy' -Name VerifiedAndReputablePolicyState }
    catch { $state = $null }
    switch ($state) {
        0 { Write-Host '[OK] Smart App Control désactivé.' }
        1 {
            Write-Host '[À FAIRE] Smart App Control actif. Il peut bloquer cet agent compilé localement (0x800711C7).' -ForegroundColor Yellow
            Write-Host 'En cas de blocage, vérifiez la provenance du code et les consignes de votre poste.'
            Write-Host 'Désactivation manuelle dans Sécurité Windows > Contrôle des applications et du navigateur > Smart App Control.'
            Write-Host 'Les versions récentes de Windows 11 permettent de le réactiver ensuite. Vérifiez votre version avant de le désactiver.'
        }
        2 { Write-Host '[INFO] Smart App Control en évaluation.' }
        default { Write-Host '[INFO] État Smart App Control indisponible. Vérifiez Sécurité Windows en cas de blocage.' }
    }
}

function Test-LeagueInstallation {
    param([string]$Lockfile)
    return (Test-Path -LiteralPath $Lockfile -PathType Leaf) -or
        (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $Lockfile) 'LeagueClient.exe') -PathType Leaf)
}

function Get-LeaguePath {
    param([switch]$Prompt)
    $value = $DefaultLockfile
    if ([IO.File]::Exists($LeaguePathFile)) { $value = [IO.File]::ReadAllText($LeaguePathFile) }
    if ($Prompt) {
        $entered = (Read-Host "Chemin complet du lockfile LoL (Entrée pour $value)").Trim().Trim('"')
        if ($entered) { $value = $entered }
    }
    if ($value -notmatch '^[A-Za-z]:\\(?:[^"<>|:*?\r\n\\]+\\)*lockfile$') {
        throw 'Indiquez le fichier lockfile sur un disque local, par exemple D:\Riot Games\League of Legends\lockfile.'
    }
    return [IO.Path]::GetFullPath($value)
}

function Test-Prerequisites {
    param([string]$Lockfile = $DefaultLockfile)
    $windows = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $compatible = $windows.InstallationType -eq 'Client' -and [int]$windows.CurrentBuildNumber -ge 10240 -and
        [Environment]::Is64BitOperatingSystem -and $env:PROCESSOR_ARCHITECTURE -eq 'AMD64'
    if ($compatible) { Write-Host "[OK] Windows x64, build $($windows.CurrentBuildNumber)." }
    else { Write-Host '[À FAIRE] Utilisez Windows 10/11 x64 et PowerShell 64 bits. https://www.microsoft.com/fr-fr/software-download/windows11' }

    $linux = $false
    $composeReady = $false
    try {
        $engine = Invoke-LocalTool 'docker.exe' "$DockerHostArgument info --format {{.OSType}}" -Capture
        $linux = $engine -eq 'linux'
    }
    catch { $linux = $false }
    if ($linux) { Write-Host '[OK] Moteur Linux de Docker Desktop accessible.' }
    else { Write-Host '[À FAIRE] Moteur Linux local non confirmé. Démarrez Docker Desktop et vérifiez vos droits. https://www.docker.com/products/docker-desktop/' }
    try {
        $compose = Invoke-LocalTool 'docker.exe' "$DockerHostArgument compose version --short" -Capture
        $composeReady = $compose -match '^v?(\d+\.\d+\.\d+)' -and [version]$Matches[1] -ge [version]'2.24.4'
    }
    catch { $composeReady = $false }
    if ($composeReady) { Write-Host "[OK] Docker Compose $compose." }
    else { Write-Host '[À FAIRE] Installez Docker Desktop avec Compose 2.24.4 ou plus récent. https://www.docker.com/products/docker-desktop/' }

    $sdk = $null
    try {
        $sdk = Get-DotnetSdk
        Write-Host "[OK] SDK .NET $($sdk.Version) conforme à global.json."
    }
    catch { Write-Host "[À FAIRE] $($_.Exception.Message)" }

    $obs = Find-ObsStudio
    if ($obs) { Write-Host "[OK] OBS Studio $obs." }
    else { Write-Host '[À FAIRE] Installez OBS Studio 30 ou plus récent. https://obsproject.com/fr/download' }

    if (Test-LeagueInstallation $Lockfile) {
        Write-Host "[OK] League of Legends. Fichier attendu en partie réelle : $Lockfile"
    }
    else {
        Write-Host "[À FAIRE] Partie réelle uniquement : ouvrez LoL ou indiquez un autre chemin que $Lockfile"
        Write-Host 'https://www.leagueoflegends.com/fr-fr/download/'
    }
    Show-AppControlState
    $address = $null
    try {
        $address = Get-LanAddress
        Write-Host "[OK] IPv4 du réseau local : $address. Utilisez un réseau de confiance en profil Privé."
    }
    catch { Write-Host "[À FAIRE] $($_.Exception.Message)" }
    return [pscustomobject]@{
        Ready = [bool]($compatible -and $linux -and $composeReady -and $sdk -and $obs -and $address)
        Sdk = $sdk
        Address = $address
    }
}
