# Contrôles locaux uniquement. Aucun état de déploiement, service externe ou conteneur.
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/test-lanceurs.ps1"
& "$PSScriptRoot/test-access-code.ps1"
& "$PSScriptRoot/test-clipboard.ps1"
& "$PSScriptRoot/test-registry.ps1"
& "$PSScriptRoot/test-kapsule-offline.ps1" -Check Simulation
$python = if ([IO.Path]::DirectorySeparatorChar -eq '\') { 'python' } else { 'python3' }
& $python -IB "$PSScriptRoot/test-caddy-storage.py"
if ($LASTEXITCODE -ne 0) { throw 'Échec du test de restauration TLS. Vérifier Python et OpenSSL.' }
