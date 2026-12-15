# Protocole docker-credential. Aucune persistance, même pour store.
param([string]$Operation)
$ErrorActionPreference = 'Stop'
switch ($Operation) {
    'list' { [Console]::WriteLine('{}'); exit 0 }
    'erase' { $null = [Console]::In.ReadToEnd(); exit 0 }
    'store' { $null = [Console]::In.ReadToEnd(); exit 0 }
    'get' {
        $registry = [Console]::In.ReadToEnd().Trim()
        if ($registry -ceq $env:LOLWATCH_REGISTRY -and $env:LOLWATCH_REGISTRY_PIPE) {
            $pipe = [IO.Pipes.NamedPipeClientStream]::new('.', $env:LOLWATCH_REGISTRY_PIPE, 'In')
            try {
                $pipe.Connect(10000)
                $reader = [IO.StreamReader]::new($pipe)
                try { $key = $reader.ReadLine() }
                finally { $reader.Dispose() }
                if ($key -cmatch '\A[A-Za-z0-9-]{36}\z') {
                    [Console]::WriteLine((@{ Username = 'nologin'; Secret = $key } | ConvertTo-Json -Compress))
                    exit 0
                }
            }
            catch { exit 1 }
            finally { $pipe.Dispose() }
        }
        [Console]::WriteLine('credentials not found in native keychain')
    }
}
exit 1
