# Contrôle hors ligne. Les lanceurs ne voient que des commandes factices.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false # Le code 37 des sondes est attendu.
$root = Split-Path -Parent $PSScriptRoot
$routes = @(
    @('demarrer-*.cmd', 'cloud\demarrer.cmd', 'scripts\demarrer-deploiement.ps1'),
    @('mettre-a-jour.cmd', 'cloud\mettre-a-jour.cmd', 'scripts\mettre-a-jour.ps1'),
    @('terminer-*.cmd', 'cloud\supprimer.cmd', 'scripts\supprimer-deploiement.ps1'),
    @('web.cmd', 'dev\web.cmd', 'scripts\start-web.ps1'),
    @('agent.cmd', 'dev\agent.cmd', 'src\LoLWatch.Agent\LoLWatch.Agent.csproj')
)
$temp = [IO.Path]::GetTempPath()
$stage = Join-Path $temp "LoL Watch $([Guid]::NewGuid().ToString('N'))"
try {
    foreach ($directory in 'dev','cloud','scripts') {
        $null = [IO.Directory]::CreateDirectory((Join-Path $stage $directory))
    }
    if ([IO.Path]::DirectorySeparatorChar -eq '/') {
        Get-ChildItem -LiteralPath "$root/cloud" -File | Where-Object Extension -in '.command','.sh','.bash' |
            Copy-Item -Destination "$stage/cloud"
        $probe = @'
Write-Output "$($MyInvocation.MyCommand.Name) $($args -join '|')"
exit 37
'@
        foreach ($route in $routes[0..2]) {
            $name = [IO.Path]::GetFileNameWithoutExtension($route[1].Replace('\','/'))
            $file = [IO.Path]::GetFileName($route[2].Replace('\','/'))
            $options = @('-Simulation', 'deux mots')
            if ($name -ne 'supprimer') { $options += '-Domaine','live' }
            [IO.File]::WriteAllText("$stage/scripts/$file", $probe)
            foreach ($extension in 'sh','command') {
                $launcher = "$stage/cloud/$name.$extension"
                if (-not (Test-Path -LiteralPath "$root/scripts/$file" -PathType Leaf) -or
                    [IO.File]::ReadAllText($launcher).Contains([char]13)) { throw "Lanceur ou cible incorrecte pour $name.$extension." }
                $lines = '' | & bash $launcher @options
                if ($LASTEXITCODE -ne 37 -or $lines -cnotcontains "$file $($options -join '|')") {
                    throw "Destination, arguments ou code de retour incorrect pour $name.$extension."
                }
            }
        }
        Write-Host '[OK] Six lanceurs Bash, arguments, espaces et codes de sortie.'
        return
    }
    Copy-Item -LiteralPath "$PSScriptRoot\lanceur-deplace.ps1" -Destination "$stage\scripts"
    foreach ($route in $routes) {
        $pattern, $new, $target = $route
        $matchesFound = @(Get-ChildItem -LiteralPath $root -File -Filter $pattern)
        if ($matchesFound.Count -ne 1) { throw "Redirection absente ou ambiguë pour $new." }
        $old = $matchesFound[0].Name
        $redirect = [IO.File]::ReadAllLines("$root\$old")
        $expected = '@powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\lanceur-deplace.ps1" {0} & "%~dp0{0}" %*' -f $new
        $launcher = [IO.File]::ReadAllText("$root\$new")
        if (-not (Test-Path -LiteralPath "$root\$target" -PathType Leaf) -or
            -not $launcher.Contains($target) -or -not $launcher.Contains('%*') -or
            $redirect.Count -ne 1 -or $redirect[0] -cne $expected) {
            throw "Lanceur incomplet pour $new."
        }
        Copy-Item -LiteralPath "$root\$old" -Destination $stage
        $probe = '@echo ' + $new + ' %~1 [%~2] %~3' + [Environment]::NewLine + '@exit /b 37'
        [IO.File]::WriteAllText("$stage\$new", $probe)
        $lines = & "$stage\$old" -Simulation 'deux mots' -Option
        if ($LASTEXITCODE -ne 37 -or $lines -cnotcontains "Ce fichier a déménagé : .\$new" -or
            $lines -cnotcontains "$new -Simulation [deux mots] -Option") {
            throw "Message, destination, arguments ou code de retour incorrect pour $old."
        }
    }
    Write-Host '[OK] Cinq redirections Windows, arguments, espaces et codes de sortie.'
}
finally {
    $folder = Get-Item -LiteralPath $stage
    if ($folder.FullName -eq $stage -and $folder.Parent.FullName -eq $temp.TrimEnd([IO.Path]::DirectorySeparatorChar) -and
        -not ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $folder.FullName -Recurse -Force
    }
}
