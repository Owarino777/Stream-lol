# The orchestrator owns this in-memory cache in its PowerShell scope. Manual calls
# have no cache and keep their usual masked prompts. No process-wide environment.
function Read-WatchSecret([string]$Name, [string]$Label) {
    $cache = Get-Variable -Name LoLWatchSecrets -ValueOnly -ErrorAction SilentlyContinue
    if ($null -ne $cache -and $cache.ContainsKey($Name)) { return $cache[$Name] }
    $secure = Read-Host $Label -AsSecureString
    try {
        $value = [Net.NetworkCredential]::new('', $secure).Password
        if ([string]::IsNullOrWhiteSpace($value) -or $value -match '[\r\n\0]') {
            throw "$Name absent ou invalide."
        }
        if ($null -ne $cache) { $cache[$Name] = $value }
        return $value
    }
    finally { $secure.Dispose() }
}

function New-WatchToken {
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    $bytes = [byte[]]::new(24)
    try {
        $random.GetBytes($bytes)
        return [Convert]::ToBase64String($bytes).Replace('+','-').Replace('/','_')
    }
    finally {
        $random.Dispose()
        [Array]::Clear($bytes, 0, $bytes.Length)
    }
}

function Assert-WatchDatabasePassword([string]$Password) {
    if ($Password -cnotmatch '\A[A-Za-z0-9_-]{16,128}\z' -or $Password -cnotmatch '[A-Z]' -or
        $Password -cnotmatch '[a-z]' -or $Password -notmatch '[0-9]' -or $Password -notmatch '[-_]') {
        throw 'Mot de passe PostgreSQL : 16 a 128 lettres, chiffres, - ou _ (avec majuscule, minuscule, chiffre et - ou _).'
    }
}

function Get-WatchTool([string]$Name) {
    if (Get-Variable -Name LoLWatchSimulation -ValueOnly -ErrorAction SilentlyContinue) {
        return "Invoke-Simulated$Name"
    }
    if ($Name -eq 'Docker') { return 'docker' }
    return Join-Path $PSScriptRoot "$Name.ps1"
}

function Copy-WatchSecret {
    $text = $input | Select-Object -First 1
    if (Get-Variable -Name LoLWatchSimulation -ValueOnly -ErrorAction SilentlyContinue) {
        $text | Invoke-SimulatedClipboard
        return
    }
    $copyId = [Guid]::NewGuid()
    $ready = [Threading.EventWaitHandle]::new($false, 'ManualReset', "Local\LoLWatch-$copyId")
    $worker = $null
    try {
        $start = [Diagnostics.ProcessStartInfo]::new("$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe")
        $start.Arguments = '-NoProfile -STA -ExecutionPolicy Bypass -File "{0}\copy-seance.ps1" -CopyId {1}' -f $PSScriptRoot, $copyId
        $start.UseShellExecute = $false
        $start.CreateNoWindow = $true
        $start.RedirectStandardInput = $true
        $worker = [Diagnostics.Process]::Start($start)
        $worker.StandardInput.WriteLine($text)
        $worker.StandardInput.Close()
        if (-not $ready.WaitOne(15000)) { throw 'Copie impossible. Verifier le presse-papiers Windows.' }
    }
    finally {
        if ($worker) { $worker.Dispose() }
        $ready.Dispose()
    }
}
