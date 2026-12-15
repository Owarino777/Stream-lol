# La commande push lance le gestionnaire Docker avec le nom du registre sur stdin.
# Seul le nom du canal local passe dans l'environnement. Aucun stockage d'identifiants.
function New-WatchRegistryPipe([string]$Name) {
    $options = [IO.Pipes.PipeOptions]::Asynchronous
    if ($PSVersionTable.PSVersion.Major -ge 7) {
        return [IO.Pipes.NamedPipeServerStream]::new($Name, 'Out', 1, 'Byte',
            ($options -bor [IO.Pipes.PipeOptions]::CurrentUserOnly))
    }
    # Le .NET Framework de Windows PowerShell 5.1 exige une ACL explicite.
    $acl = [IO.Pipes.PipeSecurity]::new()
    $user = [Security.Principal.WindowsIdentity]::GetCurrent().User
    $acl.AddAccessRule([IO.Pipes.PipeAccessRule]::new($user, 'FullControl', 'Allow'))
    return [IO.Pipes.NamedPipeServerStream]::new($Name, 'Out', 1, 'Byte', $options, 0, 0, $acl)
}

function New-WatchRegistryStart([string]$Config, [string]$Registry, [string[]]$Command) {
    [IO.File]::WriteAllText("$Config/config.json", '{"credsStore":"lolwatch"}')
    $start = [Diagnostics.ProcessStartInfo]::new((Get-WatchApplication docker))
    $start.UseShellExecute = $false
    $start.Arguments = $Command -join ' '
    $start.RedirectStandardInput = $Command[0] -eq 'login'
    $vars = $start.EnvironmentVariables
    $vars['DOCKER_CONFIG'] = $Config
    $vars.Remove('DOCKER_CONTEXT')
    $vars['DOCKER_HOST'] = $dockerEndpoint
    $vars['LOLWATCH_REGISTRY'] = $Registry
    $vars.Remove('LOLWATCH_REGISTRY_PIPE')
    if ($Command[0] -eq 'push') { $vars['LOLWATCH_REGISTRY_PIPE'] = [Guid]::NewGuid().ToString('N') }
    $bin = $PSScriptRoot
    if ((Get-WatchPlatform) -ne 'Windows') {
        # Une copie issue de Windows peut avoir perdu le bit exécutable.
        $bin = $Config
        $helper = "$bin/docker-credential-lolwatch"
        [IO.File]::Copy("$PSScriptRoot/docker-credential-lolwatch", $helper)
        & chmod 700 $helper
        if ($LASTEXITCODE -ne 0) { throw 'Gestionnaire Docker non exécutable.' }
        $vars['LOLWATCH_PWSH'] = "$PSHOME/pwsh"
        $vars['LOLWATCH_HELPER'] = "$PSScriptRoot/docker-credential-lolwatch.ps1"
    }
    $vars['PATH'] = $bin + [IO.Path]::PathSeparator + $env:PATH
    return $start
}

function Invoke-WatchRegistryProcess([Diagnostics.ProcessStartInfo]$Start) {
    # PowerShell 7 lève une erreur sur une clé absente : tester sa présence d'abord.
    $pipeName = if ($Start.EnvironmentVariables.ContainsKey('LOLWATCH_REGISTRY_PIPE')) { $Start.EnvironmentVariables['LOLWATCH_REGISTRY_PIPE'] } else { $null }
    $pipe = $process = $null
    try {
        if ($pipeName) {
            $pipe = New-WatchRegistryPipe $pipeName
            $pending = $pipe.WaitForConnectionAsync()
        }
        $process = [Diagnostics.Process]::Start($Start)
        if ($Start.RedirectStandardInput) {
            $process.StandardInput.WriteLine($LoLWatchSecrets.SCW_SECRET_KEY)
            $process.StandardInput.Close()
        }
        if ($pipe) {
            # Ne pas attendre indéfiniment si le client échoue avant d'appeler le gestionnaire.
            $timeout = [Diagnostics.Stopwatch]::StartNew()
            while (-not $pending.Wait(100)) {
                if ($process.HasExited) { throw 'Gestionnaire Docker non appelé.' }
                if ($timeout.Elapsed.TotalSeconds -ge 60) { throw 'Gestionnaire Docker inaccessible.' }
            }
            $writer = [IO.StreamWriter]::new($pipe, [Text.UTF8Encoding]::new($false), 1024, $true)
            try { $writer.WriteLine($LoLWatchSecrets.SCW_SECRET_KEY) }
            finally { $writer.Dispose() }
        }
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw 'Commande Docker refusée.' }
    }
    finally {
        if ($pipe) { $pipe.Dispose() }
        if ($process) {
            if (-not $process.HasExited) { $process.Kill() }
            $process.Dispose()
        }
    }
}

function Invoke-RegistryDocker([string]$Registry, [string[]]$Command) {
    if ($LoLWatchSimulation) {
        if ($Command[0] -eq 'login') { $LoLWatchSecrets.SCW_SECRET_KEY | & $docker @Command }
        else { & $docker @Command }
        if ($LASTEXITCODE -ne 0) { throw "Échec de docker $($Command[0])." }
        return
    }
    $config = Join-Path ([IO.Path]::GetTempPath()) "lolwatch-docker-$([Guid]::NewGuid().ToString('N'))"
    $null = [IO.Directory]::CreateDirectory($config)
    try {
        $start = New-WatchRegistryStart $config $Registry $Command
        Invoke-WatchRegistryProcess $start
    }
    catch { throw "Échec de docker $($Command[0]). $($_.Exception.Message)" }
    finally {
        [IO.File]::Delete("$config/docker-credential-lolwatch")
        [IO.File]::Delete("$config/config.json")
        [IO.Directory]::Delete($config)
    }
}
