# Le lanceur peut se fermer dès que la copie a réussi.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/deploiement-platform.ps1"
. "$PSScriptRoot/deploiement-clipboard.ps1"

function Set-WatchWindowsClipboard([string]$Marker) {
    Add-Type -AssemblyName System.Windows.Forms
    $data = New-Object Windows.Forms.DataObject
    $data.SetText(($input -join ''))
    foreach ($format in 'CanIncludeInClipboardHistory','CanUploadToCloudClipboard','ExcludeClipboardContentFromMonitorProcessing',$Marker) {
        $data.SetData($format, [IO.MemoryStream]::new([byte[]]@(0,0,0,0)))
    }
    [Windows.Forms.Clipboard]::SetDataObject($data, $true, 10, 100)
}

function Get-WatchWindowsClipboard([string]$Marker) {
    if ([Windows.Forms.Clipboard]::ContainsData($Marker)) { return [Windows.Forms.Clipboard]::GetText() }
}

function Clear-WatchWindowsClipboard {
    [Windows.Forms.Clipboard]::Clear()
}

function Remove-WatchWindowsCopy([string]$Marker) {
    $text = $input -join ''
    for ($retry = 0; $retry -lt 10; $retry++) {
        try {
            if ($text.Equals((Get-WatchWindowsClipboard $Marker))) { Clear-WatchWindowsClipboard }
            return
        }
        catch { Start-Sleep -Milliseconds 250 }
    }
    throw 'Presse-papiers Windows occupé.'
}

function Invoke-WatchClipboardCleanup($Commands) {
    $text = $input -join ''
    if ($text -cnotmatch '\A[A-Za-z0-9_-]{16,2048}\z') { throw 'Format de copie incorrect.' }
    if ($Commands) { $text | Invoke-WatchClipboardProcess $Commands.Write }
    else {
        $marker = "LoLWatch-$([Guid]::NewGuid())"
        $text | Set-WatchWindowsClipboard $marker
    }
    try {
        [Console]::Out.WriteLine('OK')
        [Console]::Out.Flush()
        Start-Sleep -Seconds 120
    }
    finally {
        if (-not $Commands) { $text | Remove-WatchWindowsCopy $marker }
        elseif ($text.Equals((Invoke-WatchClipboardProcess $Commands.Read -Read))) {
            Invoke-WatchClipboardProcess $Commands.Clear
        }
    }
}

if ($MyInvocation.InvocationName -eq '.') { return }
if (-not [Console]::IsInputRedirected) { exit 1 }
try {
    # Défense en profondeur : un BOM éventuel ne doit jamais faire partie du jeton copié.
    [Console]::In.ReadToEnd().TrimStart([char]0xFEFF) | Invoke-WatchClipboardCleanup (Get-WatchClipboardCommands)
}
catch { exit 1 }
