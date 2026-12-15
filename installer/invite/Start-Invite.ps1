param([Alias('-nouveau-code')][switch]$NouveauCode, [Alias('-lockfile')][string]$Lockfile)
. "$PSScriptRoot\..\Common.ps1"

function Find-TeacherSdk([string]$Version, [string]$Destination) {
    $candidates = @("$Destination\dotnet.exe", "$ProjectRoot\.tools\dotnet\dotnet.exe")
    $candidates += @(Get-Command dotnet.exe -CommandType Application -All -ErrorAction SilentlyContinue |
        Select-Object -ExpandProperty Source)
    foreach ($candidate in $candidates) {
        if (-not [IO.File]::Exists($candidate)) { continue }
        try {
            if ((Invoke-LocalTool $candidate '--version' -Capture) -ceq $Version) { return $candidate }
        }
        catch { continue }
    }
}

function Install-TeacherSdk([string]$Version, [string]$Destination) {
    $channel = ([version]$Version).ToString(2)
    $manual = "Téléchargez le SDK $Version x64 sur https://dotnet.microsoft.com/fr-fr/download/dotnet/$channel"
    if ((Read-Host "Installer le SDK .NET $Version dans .tools\dotnet pour ce projet ? [O/N]") -ne 'O') {
        throw $manual
    }

    # Keep the new SDK isolated until the retained ZIP matches Microsoft's release metadata.
    $ProgressPreference = 'SilentlyContinue'
    $tools = [IO.Directory]::CreateDirectory((Split-Path -Parent $Destination)).FullName
    $stage = Join-Path $tools "setup-$([Guid]::NewGuid().ToString('N'))"
    $null = [IO.Directory]::CreateDirectory($stage)
    try {
        $metadata = Invoke-RestMethod -UseBasicParsing -TimeoutSec 60 -Uri "https://builds.dotnet.microsoft.com/dotnet/release-metadata/$channel/releases.json"
        $package = $metadata.releases.sdks | Where-Object version -CEQ $Version |
            ForEach-Object { $_.files } | Where-Object name -CEQ 'dotnet-sdk-win-x64.zip' | Select-Object -First 1
        if (-not $package -or $package.hash -notmatch '\A[0-9a-f]{128}\z') { throw 'SHA-512 absent.' }
        $script = Join-Path $stage 'dotnet-install.ps1'
        $archive = Join-Path $stage 'sdk.zip'
        $target = Join-Path $stage 'sdk'
        Invoke-WebRequest -UseBasicParsing -TimeoutSec 60 -Uri 'https://dot.net/v1/dotnet-install.ps1' -OutFile $script
        & $script -Version $Version -Architecture x64 -InstallDir $target -NoPath -KeepZip -ZipPath $archive
        if ((Get-FileHash -LiteralPath $archive -Algorithm SHA512).Hash -ne $package.hash) {
            throw 'SHA-512 incorrect.'
        }
        [IO.Directory]::Move($target, $Destination)
    }
    catch { throw "Échec de l'installation ou de la vérification SHA-512. $manual" }
    finally {
        $folder = Get-Item -LiteralPath $stage -Force
        if ($folder.FullName -eq $stage -and $folder.Parent.FullName -eq $tools -and
            -not ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            [IO.Directory]::Delete($folder.FullName, $true)
        }
    }
}

function Build-TeacherAgent([string]$Dotnet) {
    $build = Join-Path $ProjectRoot '.tools\prof-build'
    $bin = Join-Path $build 'bin\LoLWatch.Agent\release'
    $stamp = Join-Path $build 'inputs'
    $sources = Get-ChildItem -LiteralPath "$ProjectRoot\src\LoLWatch.Agent","$ProjectRoot\src\LoLWatch.Core" -File -Recurse |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' -and $_.Extension -in '.cs','.csproj','.json','.props','.config' }
    $files = @($sources) + @(Get-Item -LiteralPath "$ProjectRoot\global.json","$ProjectRoot\Directory.Build.props","$ProjectRoot\NuGet.Config")
    $inputs = ($files | Sort-Object FullName | ForEach-Object {
        (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash + ' ' + $_.FullName.Substring($ProjectRoot.Length)
    }) -join [Environment]::NewLine
    $missing = 'LoLWatch.Agent.dll','LoLWatch.Core.dll','LoLWatch.Agent.deps.json','LoLWatch.Agent.runtimeconfig.json' |
        Where-Object { -not [IO.File]::Exists((Join-Path $bin $_)) }
    if ($missing -or -not [IO.File]::Exists($stamp) -or [IO.File]::ReadAllText($stamp) -cne $inputs) {
        Write-Host 'Préparation du lanceur (première ouverture, environ 1 minute)…'
        $failure = 'Compilation impossible. Vérifiez le SDK, le dossier extrait et Smart App Control (0x800711C7).'
        # Inherit both console streams so build errors reach the user, including those on stdout.
        $info = New-LocalProcessInfo $Dotnet 'build src/LoLWatch.Agent -c Release -m:1 -v quiet -nologo --tl:off -clp:ErrorsOnly --artifacts-path .tools/prof-build --no-incremental -p:UseAppHost=false -p:RestoreLockedMode=true -p:UseSharedCompilation=false -nodeReuse:false'
        $compiler = $null
        try {
            $compiler = [Diagnostics.Process]::Start($info)
            if (-not $compiler.WaitForExit(600000)) {
                $compiler.Kill()
                throw $failure
            }
            if ($compiler.ExitCode -ne 0) {
                Write-Host $failure -ForegroundColor Red
                exit $compiler.ExitCode
            }
        }
        catch { throw $failure }
        finally { if ($compiler) { $compiler.Dispose() } }
        [IO.File]::WriteAllText($stamp, $inputs)
    }
    return Join-Path $bin 'LoLWatch.Agent.dll'
}

try {
    $version = (Get-Content -LiteralPath "$ProjectRoot\global.json" -Raw | ConvertFrom-Json).sdk.version
    if ($version -notmatch '\A\d+\.\d+\.\d+\z') { throw 'Version SDK absente de global.json.' }
    $destination = Join-Path $ProjectRoot ".tools\dotnet\$version"
    $sdk = Find-TeacherSdk $version $destination
    if (-not $sdk) {
        Install-TeacherSdk $version $destination
        $sdk = Find-TeacherSdk $version $destination
        if (-not $sdk) { throw "SDK .NET $version indisponible après installation." }
    }
    $dll = Build-TeacherAgent $sdk
    $arguments = '"{0}" --invite' -f $dll
    if ($NouveauCode) { $arguments += ' --nouveau-code' }
    if ($Lockfile) { $arguments += ' --lockfile "{0}"' -f [IO.Path]::GetFullPath($Lockfile) }
    $info = New-LocalProcessInfo $sdk $arguments
    if ($env:OBS_PASSWORD) { $info.EnvironmentVariables['OBS_PASSWORD'] = $env:OBS_PASSWORD }
    $agent = [Diagnostics.Process]::Start($info)
    try { $agent.WaitForExit(); exit $agent.ExitCode }
    finally { $agent.Dispose() }
}
catch {
    if ($_.FullyQualifiedErrorId -ceq $_.Exception.Message) { Write-Host $_.Exception.Message -ForegroundColor Red }
    else { Write-Host 'Démarrage impossible. Vérifiez les droits du dossier et Smart App Control (0x800711C7).' -ForegroundColor Red }
    exit 1
}
