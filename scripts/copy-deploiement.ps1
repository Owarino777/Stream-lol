# Separate STA process so closing the launcher does not cancel the 120-second cleanup.
param([Parameter(Mandatory)][Guid]$CopyId)
$ErrorActionPreference = 'Stop'
try {
    Add-Type -AssemblyName System.Windows.Forms
    $text = [Console]::In.ReadLine()
    if ($text -cnotmatch '\A[A-Za-z0-9_-]{16,2048}\z') { exit 1 }
    $marker = "LoLWatch-$CopyId"
    $ready = [Threading.EventWaitHandle]::OpenExisting("Local\$marker")
    $data = New-Object Windows.Forms.DataObject
    $data.SetText($text)
    foreach ($format in 'CanIncludeInClipboardHistory','CanUploadToCloudClipboard','ExcludeClipboardContentFromMonitorProcessing',$marker) {
        $data.SetData($format, [IO.MemoryStream]::new([byte[]]@(0,0,0,0)))
    }
    [Windows.Forms.Clipboard]::SetDataObject($data, $true, 10, 100)
    $null = $ready.Set()
    $ready.Dispose()
    Start-Sleep -Seconds 120
    for ($retry = 0; $retry -lt 10; $retry++) {
        try {
            if ([Windows.Forms.Clipboard]::ContainsData($marker) -and [Windows.Forms.Clipboard]::GetText() -ceq $text) {
                [Windows.Forms.Clipboard]::Clear()
            }
            exit 0
        }
        catch { Start-Sleep -Milliseconds 250 }
    }
}
catch { exit 1 }
exit 1
