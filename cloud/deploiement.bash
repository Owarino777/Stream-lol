#!/bin/bash
# Fichier commun aux six lanceurs, compatible avec Bash 3.2 sur Mac.
set -eu
umask 077
cd -- "$(dirname -- "$0")/.."
case "$(basename -- "$0")" in
    demarrer.*)      script=demarrer-deploiement ;;
    mettre-a-jour.*) script=mettre-a-jour ;;
    supprimer.*)     script=supprimer-deploiement ;;
    *) exit 2 ;;
esac

# Le Terminal ouvert par le Finder peut ne pas avoir le PATH du terminal habituel.
if [[ $(uname -s) == Darwin ]]; then
    export PATH="$PATH:/opt/homebrew/bin:/usr/local/bin:/usr/local/microsoft/powershell/7:/Applications/Docker.app/Contents/Resources/bin"
fi
unset SCW_ACCESS_KEY SCW_SECRET_KEY TF_VAR_db_password DB_PASSWORD GRAFANA_PASSWORD \
    ADMIN_TOKEN AGENT_TOKEN MEDIAMTX_PUBLISH_TOKEN RIOT_API_KEY
status=0
if ! type -P pwsh >/dev/null; then
    echo "Installez PowerShell 7 (pwsh), puis rouvrez le terminal. Voir docs/DEPLOYER-DEPUIS-MAC-LINUX.md." >&2
    status=127
else
    pwsh -NoLogo -NoProfile -File "./scripts/$script.ps1" "$@" || status=$?
fi
if [[ $0 == *.command && $# == 0 && -t 0 ]]; then
    read -r -p "Appuyez sur Entrée pour fermer cette fenêtre. " _ || :
fi
exit "$status"
