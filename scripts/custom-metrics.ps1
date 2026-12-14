# Page 36. La decouverte des series peut prendre une minute apres le premier calcul.
$ErrorActionPreference = 'Stop'
$kubectl = Join-Path $PSScriptRoot 'kubectl.ps1'
& $kubectl wait --for=condition=Available apiservice/v1beta1.custom.metrics.k8s.io --timeout=90s
if ($LASTEXITCODE -ne 0) { throw 'APIService indisponible. Verifier la release adapt dans obs.' }

$path = '/apis/custom.metrics.k8s.io/v1beta1/namespaces/lol/pods/*/lol_relay_bps'
$response = & $kubectl get --raw $path --request-timeout=15s
if ($LASTEXITCODE -ne 0) { throw 'Verifier la regle debit dans Prometheus, puis attendre la decouverte par adapt.' }
$response
if (-not (($response | Out-String | ConvertFrom-Json).items)) {
    throw 'Aucune valeur lol_relay_bps. Verifier les cibles MediaMTX et la regle debit.'
}
