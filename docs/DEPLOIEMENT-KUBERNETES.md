# Kubernetes Kapsule (PDF « infra 3 - K8S », pages 18 à 27)

État au 4 décembre 2026 : **squelette prêt, jamais appliqué**. À faire **après** le TP VM (page 19 : « La VM a été supprimée en fin de séance »).

| Dossier | Page | Contenu |
| --- | --- | --- |
| `infra-kapsule/` | 19 | Terraform à state séparé : réseau privé `pn-EQUIPE`, cluster `lol-EQUIPE` (kapsule, cilium), pool `workers-EQUIPE` (1 × DEV1-M, sans autoscaling, disque local `l_ssd`, IP publique). |
| `k8s/api.yaml` | 21-22 | ConfigMap, Deployment `api` (port 8080, sonde `/health`, requests 100m/128Mi), Service NodePort 30080. |
| `k8s/mediamtx.yaml` | 23 | ConfigMap `mediamtx.yml`, Deployment `mediamtx` (Recreate, hostPort 8889/TCP et 8189/UDP+TCP, anti-affinité par nœud, métriques 9998). |
| `k8s/hpa-api.yaml` | 26 | HPA autoscaling/v2, 1 à 6 pods, cible CPU 60 %. |

Hors Git : `kubeconfig` (page 20), `terraform.tfvars`, state, plans.

## Commandes (Terraform dans Docker, clés en saisie masquée)

```powershell
Copy-Item infra-kapsule\terraform.tfvars.example infra-kapsule\terraform.tfvars   # projet, equipe, version_k8s
.\scripts\terraform-scaleway.ps1 -Module kapsule init
.\scripts\terraform-scaleway.ps1 -Module kapsule validate
.\scripts\terraform-scaleway.ps1 -Module kapsule plan -out=creation.tfplan        # attendu : 3 to add
.\scripts\terraform-scaleway.ps1 -Module kapsule apply creation.tfplan
```

Suppression en fin de séance : `plan -destroy -out=suppression.tfplan`, `apply suppression.tfplan`, `state list` vide.

## Vérifié hors ligne

`fmt`, `validate` et 3 tests à provider simulé (`infra-kapsule/tests`) ; manifestes validés par kubeconform (6 ressources valides).

## Points ouverts avant la séance

1. **Droits Scaleway** : Kubernetes, VPC (réseau privé), Relational Database ; le disque des workers est local (`l_ssd`) faute de droit Block Storage.
2. **Version Kubernetes** disponible à relever dans la console (`version_k8s`).
3. **HTTPS** : l'agent refuse d'envoyer le flux et ses clés vers une adresse publique en HTTP (`http://IP:30080`, `http://IP:8889`). Il faudra un point d'entrée HTTPS (par exemple Caddy et `sslip.io`, comme sur la VM) ou l'accord de l'enseignant.
4. **PostgreSQL** (page 22) : l'application garde ses sessions dans un fichier. Tant que ce n'est pas adapté, l'API reste à **1 pod** et le HPA (page 26) ne doit pas être appliqué : plusieurs pods ne partageraient pas les sessions.
5. **Secrets** : `lol-secrets` et `scw-registry` à créer par un script à saisie masquée (aucune valeur dans les fichiers YAML).
