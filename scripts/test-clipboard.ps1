# Aucune lecture ni écriture du presse-papiers du poste.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0
. "$PSScriptRoot/deploiement-tools.ps1"
. "$PSScriptRoot/copy-deploiement.ps1"

$sample = New-WatchToken
# Un écho local vérifie le transport réel, sans ajout de fin de ligne.
$shell = if ($PSVersionTable.PSEdition -eq 'Desktop') { 'powershell.exe' }
    elseif ((Get-WatchPlatform) -eq 'Windows') { 'pwsh.exe' } else { 'pwsh' }
$echo = [Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME $shell),
    '-NoProfile -NonInteractive -Command "[Console]::Out.Write([Console]::In.ReadToEnd())"')
if (-not $sample.Equals(($sample | Invoke-WatchClipboardProcess $echo -Read))) {
    throw 'Transport par entrée standard incorrect.'
}

function Get-WatchPlatform { return $scenario.Platform }
function Invoke-WatchClipboardProcess([Diagnostics.ProcessStartInfo]$Start, [switch]$Worker, [switch]$Read) {
    $stdin = $input -join ''
    if ($Start.Arguments.Contains($sample) -or $Start.FileName.Contains($sample) -or
        $Start.EnvironmentVariables.Values -ccontains $sample) { throw 'Secret hors de stdin.' }
    if ($Worker) {
        if ($stdin -cne $sample -or $Start.Arguments -notlike '*-File ./copy-deploiement.ps1') {
            throw 'Mauvais lanceur ou entrée de copie absente.'
        }
        if ($scenario.Platform -eq 'Windows') {
            if ($Start.FileName -notlike '*powershell.exe' -or $Start.Arguments -notlike '* -STA *') { throw 'STA absent.' }
        }
        elseif ($Start.FileName -cne 'nohup' -or $Start.Arguments -notlike 'pwsh *') { throw 'Processus Unix incorrect.' }
        $trace.Worker = $true
        return
    }
    $trace.Calls += ("$($Start.FileName) $($Start.Arguments)").Trim()
    if ($trace.Calls.Count -eq 1) {
        if ($stdin -cne $sample -or $Read) { throw 'Écriture incorrecte.' }
    }
    elseif ($stdin) { throw 'Contenu inattendu sur stdin.' }
    if ($Read) { return $trace.Current }
}
function Start-Sleep([int]$Seconds) { $trace.Delay = $Seconds }
function Set-WatchWindowsClipboard([string]$Marker) {
    if (($input -join '') -cne $sample -or $Marker -notlike 'LoLWatch-*') { throw 'Copie Windows incorrecte.' }
    $trace.Marker = $Marker
}
function Get-WatchWindowsClipboard([string]$Marker) {
    if ($Marker -cne $trace.Marker) { throw 'Marqueur Windows perdu.' }
    $trace.Checked = $true
    return $trace.Current
}
function Clear-WatchWindowsClipboard { $trace.Cleared = $true }

$cases = @(
    @{ Platform = 'Windows'; Wayland = '' },
    @{ Platform = 'MacOS'; Wayland = ''; Calls = @('pbcopy', 'pbpaste', 'pbcopy') },
    @{ Platform = 'Linux'; Wayland = 'wayland-0'; Calls = @('wl-copy --type text/plain', 'wl-paste --no-newline', 'wl-copy --clear') },
    @{ Platform = 'Linux'; Wayland = ''; Calls = @('xclip -selection clipboard -in', 'xclip -selection clipboard -out', 'xclip -selection clipboard -in') }
)
foreach ($scenario in $cases) {
    $trace = @{}
    $sample | Copy-WatchSecret
    if (-not $trace.Worker) { throw 'Processus de nettoyage absent.' }
    $commands = Get-WatchClipboardCommands -Wayland $scenario.Wayland -Display ':0'
    foreach ($current in $sample, "x$sample", "$sample`n") {
        $trace = @{ Current = $current; Calls = @(); Cleared = $false }
        $previous = [Console]::Out
        $output = [IO.StringWriter]::new()
        try {
            [Console]::SetOut($output)
            $sample | Invoke-WatchClipboardCleanup $commands
        }
        finally {
            [Console]::SetOut($previous)
            $output.Dispose()
        }
        if ($trace.Delay -ne 120 -or $output.ToString().Trim() -cne 'OK') { throw 'Délai ou confirmation incorrect.' }
        if ($scenario.Platform -eq 'Windows') {
            if (-not $trace.Checked -or $trace.Cleared -ne ($current -ceq $sample)) { throw 'Effacement Windows incorrect.' }
            continue
        }
        $expected = $scenario.Calls
        if ($current -cne $sample) { $expected = $expected[0..1] }
        if (($trace.Calls -join '|') -cne ($expected -join '|')) { throw 'Commande ou effacement incorrect.' }
    }
}
Write-Host '[OK] Presse-papiers Windows, macOS, Wayland et X11, entrée standard et nettoyage conditionnel à 120 s.'
