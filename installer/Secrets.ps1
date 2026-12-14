function Get-SecretText {
    param([Security.SecureString]$Secret)
    $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($Secret)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer) }
}

function Read-WatchTokens {
    param([string]$Path = $SecretsFile)
    if (-not [IO.File]::Exists($Path)) { throw 'Jetons absents. Lancez 1-Installer.cmd avec ce compte Windows.' }
    try {
        $encrypted = [IO.File]::ReadAllText($Path) | ConvertFrom-Json
        $tokens = @{}
        foreach ($name in $TokenNames) {
            $secure = ConvertTo-SecureString -String $encrypted.$name -ErrorAction Stop
            try { $value = Get-SecretText $secure }
            finally { $secure.Dispose() }
            if ($value -cnotmatch '\A[A-Za-z0-9_-]{32}\z' -or $tokens.Values -ccontains $value) {
                throw 'Jeton invalide.'
            }
            $tokens[$name] = $value
        }
        return $tokens
    }
    catch {
        throw 'Lecture de secrets.dat impossible. Utilisez le compte Windows et le PC de la première installation ou restaurez le fichier chiffré. Aucun jeton remplacé.'
    }
}

function Initialize-WatchTokens {
    param([string]$Path = $SecretsFile)
    if ([IO.File]::Exists($Path)) {
        $null = Read-WatchTokens $Path
        return
    }
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    $bytes = New-Object byte[] 24
    $seen = @()
    $encrypted = @{}
    $temporary = "$Path.$([Guid]::NewGuid().ToString('N')).tmp"
    try {
        foreach ($name in $TokenNames) {
            do {
                # 24 random bytes give 32 base64url characters without padding.
                $rng.GetBytes($bytes)
                $value = [Convert]::ToBase64String($bytes).Replace('+','-').Replace('/','_')
            } while ($seen -ccontains $value)
            $seen += $value
            $secure = New-Object Security.SecureString
            try {
                foreach ($character in $value.ToCharArray()) { $secure.AppendChar($character) }
                $secure.MakeReadOnly()
                $encrypted[$name] = ConvertFrom-SecureString -SecureString $secure
            }
            finally { $secure.Dispose() }
        }
        [IO.File]::WriteAllText($temporary, ($encrypted | ConvertTo-Json -Compress))
        # Move fails if another installer already wrote the file.
        [IO.File]::Move($temporary, $Path)
    }
    finally {
        $rng.Dispose()
        [Array]::Clear($bytes, 0, $bytes.Length)
        if ([IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) }
    }
}

function Read-RiotKey {
    Write-Host 'Clé de développement Riot valable 24 h sur https://developer.riotgames.com/'
    $secure = Read-Host 'Clé Riot (saisie masquée)' -AsSecureString
    try { $key = Get-SecretText $secure }
    finally { $secure.Dispose() }
    if ($key -cnotmatch '\A[A-Za-z0-9_-]{1,256}\z') {
        throw 'Clé Riot vide ou invalide. Copiez la clé sans espace puis relancez 2-Demarrer.cmd.'
    }
    return $key
}
