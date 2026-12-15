# Le lanceur et le processus de nettoyage ne partagent que deux flux anonymes.
function New-WatchClipboardWorker {
    if ((Get-WatchPlatform) -eq 'Windows') {
        $start = [Diagnostics.ProcessStartInfo]::new("$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe")
        $start.Arguments = '-NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File ./copy-deploiement.ps1'
    }
    else {
        # Rester actif si Terminal se ferme. Les trois flux sont redirigés, aucun nohup.out.
        $start = [Diagnostics.ProcessStartInfo]::new('nohup')
        $start.EnvironmentVariables['PATH'] = "${PSHOME}:$env:PATH"
        $start.Arguments = 'pwsh -NoProfile -NonInteractive -File ./copy-deploiement.ps1'
    }
    $start.WorkingDirectory = $PSScriptRoot
    return $start
}

function Get-WatchClipboardCommands([string]$Wayland = $env:WAYLAND_DISPLAY, [string]$Display = $env:DISPLAY) {
    switch (Get-WatchPlatform) {
        'Windows' { return $null } # Windows Forms dans le processus STA.
        'MacOS' {
            return @{
                Write = [Diagnostics.ProcessStartInfo]::new('pbcopy')
                Read = [Diagnostics.ProcessStartInfo]::new('pbpaste')
                Clear = [Diagnostics.ProcessStartInfo]::new('pbcopy')
            }
        }
        'Linux' {
            if ($Wayland) {
                return @{
                    Write = [Diagnostics.ProcessStartInfo]::new('wl-copy', '--type text/plain')
                    Read = [Diagnostics.ProcessStartInfo]::new('wl-paste', '--no-newline')
                    Clear = [Diagnostics.ProcessStartInfo]::new('wl-copy', '--clear')
                }
            }
            if ($Display) {
                return @{
                    Write = [Diagnostics.ProcessStartInfo]::new('xclip', '-selection clipboard -in')
                    Read = [Diagnostics.ProcessStartInfo]::new('xclip', '-selection clipboard -out')
                    Clear = [Diagnostics.ProcessStartInfo]::new('xclip', '-selection clipboard -in')
                }
            }
        }
    }
    throw 'Presse-papiers inaccessible. Utiliser une session graphique locale.'
}

function Assert-WatchClipboardAvailable {
    if (-not (Test-Path -LiteralPath "$PSScriptRoot/copy-deploiement.ps1" -PathType Leaf)) {
        throw 'Fichier de copie protégé absent. Vérifier scripts/copy-deploiement.ps1.'
    }
    $commands = Get-WatchClipboardCommands
    if ($commands) {
        foreach ($program in 'nohup', $commands.Write.FileName, $commands.Read.FileName) {
            if (-not (Get-Command -Name $program -CommandType Application -ErrorAction SilentlyContinue)) {
                throw "Presse-papiers indisponible. Installer $program avant de continuer."
            }
        }
    }
}

function Invoke-WatchClipboardProcess([Diagnostics.ProcessStartInfo]$Start, [switch]$Worker, [switch]$Read) {
    $Start.UseShellExecute = $false
    $Start.CreateNoWindow = $true
    $Start.RedirectStandardInput = $Start.RedirectStandardOutput = $Start.RedirectStandardError = $true
    if ($PSVersionTable.PSVersion.Major -ge 7) {
        $Start.StandardInputEncoding = [Text.UTF8Encoding]::new($false)
        $process = [Diagnostics.Process]::Start($Start)
    }
    else {
        # Windows PowerShell 5.1 écrit l'entrée standard avec [Console]::InputEncoding. Lancé par -File,
        # cet encodage peut être UTF-8 avec BOM : U+FEFF précéderait alors le jeton copié.
        $previous = $null
        try { $previous = [Console]::InputEncoding; [Console]::InputEncoding = [Text.UTF8Encoding]::new($false) } catch { }
        try { $process = [Diagnostics.Process]::Start($Start) }
        finally { if ($previous) { try { [Console]::InputEncoding = $previous } catch { } } }
    }
    try {
        # WriteLine ajouterait un caractère au jeton. L'entrée vide efface pbcopy et xclip.
        $process.StandardInput.Write(($input -join ''))
        $process.StandardInput.Close()
        if ($Worker) {
            $ready = $process.StandardOutput.ReadLineAsync()
            if (-not $ready.Wait(15000) -or $ready.Result -cne 'OK') {
                throw 'Échec de la copie. Vérifier le presse-papiers de la session graphique.'
            }
            return
        }
        if (-not $process.WaitForExit(5000)) {
            $process.Kill()
            throw 'Délai du presse-papiers dépassé.'
        }
        if ($process.ExitCode -ne 0) { throw 'Échec de la commande de presse-papiers.' }
        if ($Read) {
            # Ne jamais tronquer des fins de ligne ni charger un gros contenu recopié entre-temps.
            $bytes = [byte[]]::new(2049)
            $length = 0
            while ($length -lt $bytes.Length) {
                $count = $process.StandardOutput.BaseStream.Read($bytes, $length, $bytes.Length - $length)
                if (-not $count) { break }
                $length += $count
            }
            return [Text.Encoding]::UTF8.GetString($bytes, 0, $length)
        }
    }
    finally { $process.Dispose() }
}
