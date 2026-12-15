#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
unset ADMIN_TOKEN AGENT_TOKEN MEDIAMTX_PUBLISH_TOKEN RIOT_API_KEY
export DOTNET_CLI_HOME="$PWD/.tools/cli-home" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export DOTNET_PROCESSOR_COUNT=2 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true

version=$(sed -nE 's/^[[:space:]]*"version"[[:space:]]*:[[:space:]]*"([0-9]+\.[0-9]+\.[0-9]+)".*/\1/p' global.json)
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "Version SDK absente de global.json." >&2; exit 1; }
sdk="$PWD/.tools/dotnet/$version"
download="https://dotnet.microsoft.com/fr-fr/download/dotnet/${version%.*}"
if [[ $(uname -s) == Darwin ]]; then
    download="$download (installateur .pkg pour Apple Silicon ou Intel)"
    hash=(shasum -a 256)
else
    hash=(sha256sum)
fi

dotnet=
for candidate in "$sdk/dotnet" "$PWD/.tools/dotnet/dotnet" "$(type -P dotnet || :)" \
    "$HOME/.dotnet/dotnet" /usr/local/share/dotnet/dotnet /opt/homebrew/bin/dotnet; do
    if [[ -x "$candidate" ]] && [[ $("$candidate" --version 2>/dev/null) == "$version" ]]; then
        dotnet=$candidate
        break
    fi
done
if [[ -z "$dotnet" ]]; then
    read -r -p "Installer le SDK .NET $version dans .tools/dotnet pour ce projet ? [O/N] " choice || choice=N
    if [[ "$choice" != [Oo] ]]; then echo "Installation manuelle du SDK $version sur $download"; exit 1; fi
    mkdir -p .tools
    installer=$(mktemp "$PWD/.tools/dotnet-install.XXXXXXXX")
    trap 'rm -f -- "$installer"' EXIT
    dotnet="$sdk/dotnet"
    if ! curl --proto '=https' --proto-redir '=https' -fsSL --max-time 60 \
        https://dot.net/v1/dotnet-install.sh -o "$installer" ||
        ! bash "$installer" --version "$version" --install-dir "$sdk" --no-path ||
        [[ $("$dotnet" --version) != "$version" ]]; then
        echo "Installation impossible. Téléchargez le SDK $version sur $download" >&2
        exit 1
    fi
    rm -f -- "$installer"
    trap - EXIT
fi

# Hash relative names and contents to detect deletions and changes with preserved timestamps.
build=.tools/prof-build
bin="$build/bin/LoLWatch.Agent/release"
inputs=$(
    find src/LoLWatch.Agent src/LoLWatch.Core global.json Directory.Build.props NuGet.Config \
        \( -name bin -o -name obj \) -prune -o \
        -type f \( -name '*.cs' -o -name '*.csproj' -o -name '*.json' -o -name '*.props' -o -name '*.Config' \) \
        -exec "${hash[@]}" {} + | LC_ALL=C sort | "${hash[@]}"
)
if [[ ! -f "$bin/LoLWatch.Agent.dll" || ! -f "$bin/LoLWatch.Core.dll" || ! -f "$bin/LoLWatch.Agent.runtimeconfig.json" ||
    ! -f "$bin/LoLWatch.Agent.deps.json" || ! -f "$build/inputs" || $(<"$build/inputs") != "$inputs" ]]; then
    echo "Préparation du lanceur (première ouverture, environ 1 minute)…"
    "$dotnet" build src/LoLWatch.Agent -c Release -m:1 -v quiet -nologo --tl:off -clp:ErrorsOnly --artifacts-path "$build" --no-incremental \
        -p:UseAppHost=false -p:RestoreLockedMode=true -p:UseSharedCompilation=false -nodeReuse:false
    printf '%s\n' "$inputs" > "$build/inputs"
fi
exec "$dotnet" "$bin/LoLWatch.Agent.dll" --invite "$@"
