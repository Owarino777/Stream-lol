#!/bin/bash
# Depuis un ZIP, si Gatekeeper bloque ce lanceur, faites un clic droit puis Ouvrir.
/bin/bash "$(dirname "$0")/lolwatch-prof.sh" "$@"
status=$?
if (( status != 0 )); then
    read -r -p "Appuyez sur Entrée pour fermer cette fenêtre. " _
fi
exit "$status"
