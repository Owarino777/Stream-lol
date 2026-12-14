param([Parameter(Mandatory)][string]$Lockfile)
. "$PSScriptRoot\Common.ps1"
. "$PSScriptRoot\Secrets.ps1"
. "$PSScriptRoot\Lifecycle.ps1"

try {
    $Host.UI.RawUI.WindowTitle = 'LoL Watch - agent Windows'
    Write-Host 'Dans OBS > Outils > Paramètres du serveur WebSocket, retrouvez le mot de passe du serveur (port 4455).'
    Write-Host 'Saisissez uniquement ce mot de passe ici. Aucun caractère ne sera affiché.'
    $sdk = Get-DotnetSdk
    $info = New-AgentProcessInfo $sdk.Path $Lockfile (Read-WatchTokens)
    # No redirection: the child inherits this new interactive console for Console.ReadKey.
    $agent = [Diagnostics.Process]::Start($info)
    try {
        $info.EnvironmentVariables.Clear()
        if ($agent.WaitForExit(700)) { throw 'Échec au démarrage.' }
        $temporary = "$AgentRecord.$($agent.Id).tmp"
        try {
            $record = @{
                id = $agent.Id
                started = $agent.StartTime.ToUniversalTime().Ticks.ToString()
                executable = $agent.Path
                arguments = $info.Arguments
            }
            [IO.File]::WriteAllText($temporary, ($record | ConvertTo-Json -Compress))
            [IO.File]::Move($temporary, $AgentRecord)
        }
        catch {
            if (-not $agent.HasExited) { $agent.Kill() }
            throw 'Enregistrement du processus impossible.'
        }
        finally { if ([IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) } }
        $agent.WaitForExit()
        # A controlled stop by 3-Arreter terminates dotnet with code -1.
        if ($agent.ExitCode -notin 0,-1) { throw "Fin inattendue de l'agent." }
    }
    finally { $agent.Dispose() }
}
catch {
    Write-Host "Vérifiez le SDK, les jetons, Smart App Control (0x800711C7) et la présence éventuelle d'un autre agent LoL Watch." -ForegroundColor Red
    $null = Read-Host 'Consultez le message ci-dessus puis appuyez sur Entrée'
    exit 1
}
