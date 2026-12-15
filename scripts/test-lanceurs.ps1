# Contrôle Windows hors ligne. Les redirections ne voient que des commandes factices.
$ErrorActionPreference = 'Stop'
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
    if ($folder.FullName -eq $stage -and $folder.Parent.FullName -eq $temp.TrimEnd('\') -and
        -not ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $folder.FullName -Recurse -Force
    }
}
