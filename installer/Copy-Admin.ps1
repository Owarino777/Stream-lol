param([Parameter(Mandatory)][Guid]$CopyId)
# Separate STA process: closing the launcher does not cancel the 60-second cleanup.
. "$PSScriptRoot\Common.ps1"
. "$PSScriptRoot\Secrets.ps1"

try {
    Add-Type -AssemblyName System.Windows.Forms
    $ready = [Threading.EventWaitHandle]::OpenExisting("Local\LoLWatch-$CopyId")
    $token = (Read-WatchTokens).ADMIN_TOKEN
    $data = New-Object Windows.Forms.DataObject
    $data.SetText($token)
    $marker = "LoLWatch-$CopyId"
    foreach ($format in 'CanIncludeInClipboardHistory','CanUploadToCloudClipboard',$marker) {
        $data.SetData($format, [IO.MemoryStream]::new([byte[]]@(0,0,0,0)))
    }
    [Windows.Forms.Clipboard]::SetDataObject($data, $true, 10, 100)
    $null = $ready.Set()
    $ready.Dispose()
    Start-Sleep -Seconds 60
    for ($retry = 0; $retry -lt 10; $retry++) {
        try {
            if ([Windows.Forms.Clipboard]::ContainsData($marker) -and [Windows.Forms.Clipboard]::GetText() -ceq $token) {
                [Windows.Forms.Clipboard]::Clear()
            }
            exit 0
        }
        catch { Start-Sleep -Milliseconds 250 }
    }
}
catch { exit 1 }
exit 1
