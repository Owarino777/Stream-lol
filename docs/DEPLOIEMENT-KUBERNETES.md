# Kubernetes Kapsule (PDF « infra 3 - K8S », pages 18 à 27)

État au 4 décembre 2026 : **déployé, testé puis supprimé** (voir la séance ci-dessous). Le TP VM qui précède (page 19) est fait.

| Élément | Page | Contenu |
| --- | --- | --- |
| `infra-kapsule/` | 19, 20, 22 | Terraform à state séparé : réseau privé `pn-EQUIPE`, cluster `lol-EQUIPE` (Kubernetes 1.37.2, cilium), pool `workers-EQUIPE` (1 × DEV1-M, sans autoscaling, disque local, IP publique), **PostgreSQL** `lol-db-EQUIPE` (DB-DEV-S, réseau privé uniquement), registre privé `lol-EQUIPE`. |
| `k8s/api.yaml` | 21-22 | Deployment `api` (port 8080, sonde `/health`, requests 100m/128Mi), Service NodePort 30080. |
| `k8s/mediamtx.yaml` | 23 | Relais MediaMTX (Recreate, hostPort 8889/TCP et 8189/UDP+TCP, anti-affinité par nœud, métriques 9998) et Service interne. |
| `k8s/caddy.yaml` | — | **HTTPS** : Caddy en hostPort 80/443, certificats pour `app.IP.sslip.io` et `video.IP.sslip.io`. |
| `k8s/hpa-api.yaml` | 26 | HPA 1 à 6 pods, cible CPU 60 %. |
| `scripts/kubectl.ps1` | 20 | kubectl 1.37 dans Docker (Smart App Control), kubeconfig monté en lecture seule. |
| `scripts/configure-k8s.ps1` | 20-26 | IP du worker, ConfigMap, Secrets (saisie masquée, entrée standard uniquement), manifestes. |

## Séance du 4 décembre 2026

| Étape | Résultat |
| --- | --- |
| Plan validé par l'enseignant | `5 to add` (réseau privé, cluster 1.37.2, 1 worker DEV1-M, PostgreSQL-16, registre). |
| `apply` | `5 added` en 4 min 30 ; worker `Ready`, IP publique attribuée. |
| Image | `lol-watch-web:tp1` poussée dans le registre privé. |
| `configure-k8s.ps1` | Namespace, ConfigMap, Secrets et manifestes appliqués ; pods api, mediamtx et caddy `Running`. |
| Pare-feu | Le groupe de sécurité Kapsule refusait toute entrée (Let's Encrypt en échec) : règles 80, 443, 8189 TCP/UDP et 30080 ajoutées par Terraform (`1 added`). |
| HTTPS | Certificats obtenus pour `app.` et `video.IP.sslip.io` ; NodePort 30080 = 200. |
| Vidéo | QR lu sur téléphone (validé par l'enseignant). |
| Page 22 | Pod api supprimé pendant la diffusion : l'agent attend (« Serveur indisponible »), puis `stop acceptée` pour la même session, retrouvée dans PostgreSQL. |
| Suppression | `6 to destroy` relu, `6 destroyed`, `state list` vide ; kubeconfig, plans et sauvegarde du state effacés, `docker logout`. |

Non fait faute de temps : second plan **No changes**, HPA et test de charge (pages 26-27), préparés ci-dessous.

## Deux écarts au PDF, voulus

1. **HTTPS au lieu de `http://IP:8889` et `http://IP:30080`.** L'agent refuse d'envoyer le flux et ses clés vers une adresse publique en HTTP. Caddy fait comme sur la VM ; le média WebRTC passe toujours en direct par 8189. Le NodePort 30080 reste disponible pour le contrôle de la page 22.
2. **Disques locaux** (`l_ssd` pour le worker, `lssd` pour PostgreSQL) : le compte n'a pas le droit Block Storage.

## PostgreSQL et sessions partagées (page 22)

- Avec `DATABASE_URL`, l'application stocke les sessions dans PostgreSQL ; sans elle, dans le fichier JSON (VM). Même logique métier dans les deux cas.
- Chaque changement s'exécute dans une transaction derrière un verrou consultatif : deux pods ne livrent jamais la même mission à l'agent.
- La clé spectateur n'est conservée que jusqu'à la remise de la mission à l'agent, puis effacée.
- Un pod qui redémarre garde les sessions actives (les autres pods les servent toujours).
- Le mot de passe PostgreSQL est une **variable éphémère** (`password_wo`) : saisi masqué, jamais écrit dans le state ni dans le plan. Il faut donc le retaper à l'`apply`.

## Procédure

Prérequis : droits Kubernetes, VPC, Relational Database et Container Registry ; Docker Desktop ; un mot de passe PostgreSQL généré dans KeePassXC (16 caractères minimum, majuscule, minuscule, chiffre, `-` ou `_`).

```powershell
# 1. Infrastructure (pages 19, 22) : attendu « 6 to add » (avec les règles du pare-feu du worker)
.\scripts\terraform-scaleway.ps1 -Module kapsule plan -out=creation.tfplan
.\scripts\terraform-scaleway.ps1 -Module kapsule apply creation.tfplan
.\scripts\terraform-scaleway.ps1 -Module kapsule output      # db_host, registry_endpoint, pool_nodes

# 2. Kubeconfig (page 20) : console Scaleway > Kubernetes > lol-EQUIPE > Download kubeconfig,
#    enregistrer sous .tools\kubeconfig-lol.yaml (ignoré par Git)
.\scripts\kubectl.ps1 get nodes -o wide

# 3. Image du web (page 20), tag fixe
[System.Net.NetworkCredential]::new('', (Read-Host 'Secret key Scaleway' -AsSecureString)).Password | docker login rg.fr-par.scw.cloud -u nologin --password-stdin
docker build -t rg.fr-par.scw.cloud/lol-EQUIPE/lol-watch-web:tp1 .
docker push rg.fr-par.scw.cloud/lol-EQUIPE/lol-watch-web:tp1

# 4. Configuration, secrets et manifestes (pages 21 à 23)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\configure-k8s.ps1 -DatabaseHost DB_HOST
.\scripts\kubectl.ps1 get pods -n lol -o wide

# 5. Autoscaling (page 26), après installation de Metrics Server si kubectl top pods échoue
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\configure-k8s.ps1 -DatabaseHost DB_HOST -WithAutoscaling
```

Test : `https://app.IP.sslip.io`, agent `--server https://app.IP.sslip.io`, QR en 4G. Second plan : `plan` → **No changes**.

Suppression en fin de séance : `plan -destroy -out=suppression.tfplan` (attendu **6 to destroy**), `apply suppression.tfplan`, `state list` vide, puis effacer `.tools\kubeconfig-lol.yaml`, les `.tfplan` et `docker logout rg.fr-par.scw.cloud`.

## Prochaine séance : autoscaling et test de charge (pages 26-27)

Préparé et vérifié hors ligne. Après le déploiement habituel (étapes 1 à 4 ci-dessus) :

```powershell
# 1. Métriques (page 26) : Kapsule fournit normalement Metrics Server
.\scripts\kubectl.ps1 top pods -n lol
#    Si « Metrics API not available » : installer Metrics Server
#    .\scripts\kubectl.ps1 apply -f https://github.com/kubernetes-sigs/metrics-server/releases/download/v0.8.0/components.yaml

# 2. HPA + route de charge (page 27) : la route /api/public/load n'existe qu'avec -WithLoadTest
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\configure-k8s.ps1 -DatabaseHost DB_HOST -WithAutoscaling -WithLoadTest
.\scripts\kubectl.ps1 get hpa -n lol          # attendu : TARGETS cpu: x%/60%, MINPODS 1, MAXPODS 6

# 3. Deuxième terminal : observations datées toutes les 15 s (aussi dans .tools\hpa-observations.log)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\watch-hpa.ps1 -Minutes 12

# 4. Premier terminal : charge k6 (1 min à 5, 3 min à 20 utilisateurs, puis arrêt)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\k6.ps1 -Url https://app.IP.sslip.io/api/public/load

# 5. Après le test : désactiver la route de charge (le HPA reste)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\configure-k8s.ps1 -DatabaseHost DB_HOST -WithAutoscaling
```

Attendu (page 27, « deux observations datées ») : pendant la charge, CPU au-dessus de 60 % et réplicas qui montent jusqu'à 6 au plus ; après l'arrêt, retour à 1 pod. Le retour est lent : le HPA attend par défaut **5 minutes** de stabilisation avant de réduire. Noter l'heure de fin de k6 et celle du retour à 1 pod (délai demandé page 27).

Choix :

- Route `/api/public/load` : calcul local borné (100 000 SHA-256, environ 35 ms de CPU), sans appel à Riot, sans paramètre ni stockage. Elle échappe à la limite de 120 requêtes/min (k6 part d'une seule adresse) et n'existe que si `LOAD_TEST_ROUTE=true`.
- Le Deployment `api` ne fixe plus `replicas` : le HPA le pilote sans être réécrit à chaque déploiement (page 26).
- k6 1.4.2 dans Docker (`grafana/k6`), comme Terraform et kubectl.
- Sessions dans PostgreSQL : les pods ajoutés par le HPA servent les mêmes sessions.

Vérifié le 4 décembre 2026 : test web (route absente par défaut, présente et non limitée avec `LOAD_TEST_ROUTE`), mesure de la route (35 ms sur 1 CPU), essai k6 de 10 s contre une instance locale (277 requêtes, 100 % de réussite, CPU saturé), manifestes valides.

## Vérifié hors ligne (4 décembre 2026)

- 130 tests .NET (avec le test de la route de charge), dont 6 sur un vrai PostgreSQL 17 (4 « pods » en parallèle : mission livrée une seule fois ; clé effacée après remise ; ordre d'arrêt livré une fois ; redémarrage sans perte).
- Deux conteneurs web sur la même base : session créée sur l'un, réclamée sur l'autre, réclamation suivante vide, état et autorisation de lecture partagés, survie au redémarrage.
- Terraform : `fmt`, `validate`, 6 tests (cluster, worker, PostgreSQL privé, registre privé, ports du worker, refus d'un mot de passe faible). Transport du mot de passe vérifié avec de fausses valeurs (plan et apply).
- Manifestes : kubeconform, 8 ressources valides.

## Constaté en séance

- `PostgreSQL-16` accepté ; `hostPort` fonctionne avec cilium sur Kapsule.
- Le groupe de sécurité Kapsule refuse tout en entrée : les ports sont ouverts par `scaleway_instance_security_group_rules.workers`.
- Le kubeconfig administrateur est aussi dans le state Terraform local : il peut en être extrait vers `.tools\kubeconfig-lol.yaml` sans passer par la console.
- Le plan de suppression compte **6** ressources (avec les règles du pare-feu).
