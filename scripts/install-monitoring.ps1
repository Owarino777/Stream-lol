# Installation ou retrait de la supervision du TP Kapsule.
param([switch]$Uninstall)
$ErrorActionPreference = 'Stop'
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$scripts = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$kubectl = Join-Path $scripts 'kubectl.ps1'
$helm = Join-Path $scripts 'helm.ps1'

function Invoke-MonitoringHelm {
    & $helm @args
    if ($LASTEXITCODE -ne 0) { throw "Echec de Helm ($($args[0])). Consulter le message ci-dessus." }
}

# Ne pas prendre possession d'un namespace partage, ni le supprimer par erreur.
$owner = & $kubectl get namespace monitoring --ignore-not-found -o 'jsonpath={.metadata.name}/{.metadata.labels.lol-watch-monitoring}'
if ($LASTEXITCODE -ne 0) { throw 'Lecture du namespace monitoring impossible. Verifier le kubeconfig.' }
if ($owner -and $owner -ne 'monitoring/true') {
    throw 'Le namespace monitoring existe deja et ne porte pas le label lol-watch-monitoring=true.'
}

if ($Uninstall) {
    if ($owner) {
        # Helm retire aussi les roles et les liaisons de roles de portee cluster.
        foreach ($release in 'grafana', 'prometheus') {
            Invoke-MonitoringHelm uninstall $release --namespace monitoring --ignore-not-found --wait --timeout 8m
        }
        # Le Secret est supprime avec le namespace dedie.
        & $kubectl delete namespace monitoring --ignore-not-found --timeout=5m
        if ($LASTEXITCODE -ne 0) { throw 'Suppression du namespace monitoring inachevee.' }
        & docker volume rm lol-watch-helm-cache lol-watch-helm-config
        if ($LASTEXITCODE -ne 0) { throw 'Supervision retiree du cluster, mais volumes Helm locaux encore presents.' }
    }
    Write-Host 'Supervision retiree du cluster.'
    return
}

$secure = Read-Host 'Mot de passe administrateur de Grafana (16 caracteres minimum)' -AsSecureString
$bytes = $null
try {
    if ($secure.Length -lt 16) { throw 'Le mot de passe Grafana doit contenir au moins 16 caracteres.' }
    @'
apiVersion: v1
kind: Namespace
metadata:
  name: monitoring
  labels:
    lol-watch-monitoring: "true"
'@ | & $kubectl apply --server-side --field-manager=lol-watch -f -
    if ($LASTEXITCODE -ne 0) { throw 'Creation du namespace monitoring refusee.' }

    # Base64 permet les guillemets, accents et autres caracteres sans interpolation YAML.
    $bytes = [System.Text.Encoding]::UTF8.GetBytes([System.Net.NetworkCredential]::new('', $secure).Password)
    $setup = @"
apiVersion: v1
kind: Secret
metadata:
  name: grafana-admin
  namespace: monitoring
type: Opaque
data:
  admin-user: "$([Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes('admin')))"
  admin-password: "$([Convert]::ToBase64String($bytes))"
"@
    # Ne recuperer que le numero de version Kubernetes, sans les donnees du Secret.
    $revision = $setup | & $kubectl apply --server-side --field-manager=lol-watch -f - -o 'jsonpath={.metadata.resourceVersion}'
    if ($LASTEXITCODE -ne 0 -or -not $revision) { throw 'Application du Secret grafana-admin impossible.' }
}
finally {
    $secure.Dispose()
    if ($bytes) { [Array]::Clear($bytes, 0, $bytes.Length) }
    $setup = $bytes = $null
}

# repo add --force-update recharge aussi l'index si le depot existe deja.
Invoke-MonitoringHelm repo add prometheus-community https://prometheus-community.github.io/helm-charts --force-update
Invoke-MonitoringHelm repo add grafana https://grafana-community.github.io/helm-charts --force-update

Invoke-MonitoringHelm upgrade --install prometheus prometheus-community/prometheus --version 31.2.0 `
    --namespace monitoring --values /monitoring/prometheus-values.yaml --wait --timeout 8m --hide-notes

# Le chart ne suit pas le Secret externe. Sa version declenche le remplacement du pod si besoin.
Invoke-MonitoringHelm upgrade --install grafana grafana/grafana --version 15.0.0 `
    --namespace monitoring --values /monitoring/grafana-values.yaml --wait --timeout 8m --hide-notes `
    --set-string "podAnnotations.lol-watch-revision=$revision"

Write-Host 'Dans un autre terminal, lancer la redirection vers http://localhost:3000 (utilisateur admin).'
Write-Host 'powershell -NoProfile -ExecutionPolicy Bypass -File scripts\grafana.ps1'
