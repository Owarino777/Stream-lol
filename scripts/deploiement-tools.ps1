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

function Read-WatchGrafanaPassword {
    $password = Read-WatchSecret GRAFANA_PASSWORD 'Mot de passe Grafana et Prometheus (16 caracteres minimum, 72 octets UTF-8 maximum)'
    if ($password.Length -lt 16 -or [Text.Encoding]::UTF8.GetByteCount($password) -gt 72) {
        throw 'Mot de passe Grafana : 16 caracteres minimum et 72 octets UTF-8 maximum pour bcrypt.'
    }
    return $password
}

function Get-WatchDomains {
    $config = & (Get-WatchTool kubectl) get configmap lol-config -n lol --request-timeout=20s -o json
    if ($LASTEXITCODE -ne 0) { throw 'Lecture des domaines dans lol-config impossible.' }
    $data = ($config | Out-String | ConvertFrom-Json).data
    Assert-WatchDomains $data
    return $data
}

function Test-WatchAppDomain([string]$Domain, [string]$ExpectedIP) {
    $ip = $null
    return $Domain -cmatch '\Aapp[a-z0-9]{0,8}-([0-9.]+)\.sslip\.io\z' -and
        [Net.IPAddress]::TryParse($Matches[1], [ref]$ip) -and $ip.AddressFamily -eq 'InterNetwork' -and
        $ip.ToString() -ceq $Matches[1] -and (-not $PSBoundParameters.ContainsKey('ExpectedIP') -or $Matches[1] -ceq $ExpectedIP)
}

function Assert-WatchDomains($data) {
    $ip = $data.PUBLIC_IP
    if (-not (Test-WatchAppDomain $data.APP_DOMAIN $ip) -or
        $data.GRAFANA_DOMAIN -cne "grafana-$ip.sslip.io" -or $data.PROMETHEUS_DOMAIN -cne "prometheus-$ip.sslip.io") {
        throw 'Domaines du site ou de la supervision invalides dans lol-config. Relancer configure-k8s.ps1.'
    }
}

function Show-WatchMonitoring($Domains) {
    Write-Host "Grafana : https://$($Domains.GRAFANA_DOMAIN)"
    Write-Host "Prometheus : https://$($Domains.PROMETHEUS_DOMAIN)"
    Write-Host 'Connexion web aux deux services avec admin et le mot de passe Grafana.'
    Write-Host 'Tunnels facultatifs : .\scripts\grafana.ps1 et .\scripts\prometheus.ps1'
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
        $start.Arguments = '-NoProfile -STA -ExecutionPolicy Bypass -File "{0}\copy-deploiement.ps1" -CopyId {1}' -f $PSScriptRoot, $copyId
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
