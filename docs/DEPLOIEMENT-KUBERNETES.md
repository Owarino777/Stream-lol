# Kubernetes Kapsule (PDF « infra 3 - K8S », pages 18 à 27)

Le cluster du 4 décembre 2026 a été **déployé, testé puis supprimé**. Au 14 décembre, la sélection du relais par l'API, la supervision, le HPA et le test k6 restent à essayer sur Kapsule.

**Ordre de la séance** — Déploiement → lecture par QR et contrôle du relais → supervision → HPA et k6 avec Grafana ouvert → second plan Terraform → suppression.

| Élément | Page | Contenu |
| --- | --- | --- |
| `infra-kapsule/` | 19, 20, 22 | Terraform à state séparé : réseau privé `pn-EQUIPE`, cluster `lol-EQUIPE` (Kubernetes 1.37.4 ; 1.37.2 refusée par Scaleway le 14 décembre, cilium), pool `workers-EQUIPE` (1 × DEV1-M, sans autoscaling, disque local, IP publique), **PostgreSQL** `lol-db-EQUIPE` (DB-DEV-S, réseau privé uniquement), registre privé `lol-EQUIPE`. |
| `k8s/api.yaml` | 21-22 | Deployment `api` (port 8080, sonde `/health`, requests 100m/128Mi), Service NodePort 30080. |
| `k8s/mediamtx.yaml` | 23–24 | Relais MediaMTX (Recreate, hostPort 8889/TCP et 8189/UDP+TCP, anti-affinité par nœud, métriques 9998) et Service interne. |
| `k8s/caddy.yaml` | 24 | DaemonSet Caddy en hostPort 80/443, signalisation HTTPS vers le relais du même worker. |
| `k8s/rbac.yaml` | 24 | Comptes de service `relay` et `api`, rôles et liaisons pour la découverte. |
| `k8s/hpa-api.yaml` | 26 | HPA 1 à 6 pods, cible CPU 60 %. |
| `scripts/kubectl.ps1` | 20 | kubectl 1.37 dans Docker (Smart App Control), kubeconfig monté en lecture seule. |
| `scripts/configure-k8s.ps1` | 20-26 | IP du site, nombre de relais, ConfigMap, Secrets (saisie masquée, entrée standard uniquement), manifestes. |
| [install-monitoring.ps1](../scripts/install-monitoring.ps1) et [k8s/monitoring](../k8s/monitoring/) | 3, 20 | Installation des deux charts avec [Helm dans Docker](../scripts/helm.ps1) et [accès local à Grafana](../scripts/grafana.ps1). |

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

## Un relais par worker (page 24)

**Implémentée, à valider en séance.** Le QR déjà testé le 4 décembre utilisait un seul relais fixe. La VM et Compose gardent ce fonctionnement par défaut avec `MEDIAMTX_PUBLIC_URL`.

### Du worker au téléphone

1. [configure-k8s.ps1](../scripts/configure-k8s.ps1) compte les workers non cordonnés, hors plan de contrôle. Il fixe le nombre de réplicas du Deployment MediaMTX et retient l'IPv4 publique du plus ancien pour `APP_DOMAIN`. L'anti-affinité interdit deux relais sur le même worker. Le DaemonSet place un Caddy sur chaque worker.
2. Dans les deux pods, la Downward API fournit `spec.nodeName` à un conteneur d'initialisation. Celui-ci lit le nœud avec `kubectl get node`, prend sa première `ExternalIP` IPv4 et écrit la configuration dans un `emptyDir`. Sans cette adresse, l'initialisation échoue. MediaMTX annonce cette IP dans `webrtcAdditionalHosts` et accepte l'origine HTTPS du nœud dans `webrtcAllowOrigins`.
3. Le modèle commun `RELAY_URL_TEMPLATE=https://video.{ip}.sslip.io` donne à Caddy, MediaMTX et l'API la même origine. Chaque Caddy transmet la signalisation vidéo au Service `mediamtx`, en `internalTrafficPolicy: Local` : il atteint uniquement le relais de son propre worker. Le média WebRTC passe directement par 8189 UDP ou TCP. Seul le Caddy du worker du site demande également le certificat de `APP_DOMAIN` et relaie le web au Service `api`.
4. Avec `RELAY_DISCOVERY=kubernetes`, [l'annuaire](../src/LoLWatch.Web/Relays/) interroge `https://kubernetes.default.svc` avec le namespace, le jeton et l'autorité du compte de service. Il retient les pods `app=mediamtx` en phase `Running` avec `Ready=True`, puis retrouve chaque origine via `spec.nodeName` et l'IPv4 externe. Chaque pod API garde cette liste au plus 15 s. Le rafraîchissement dispose de 3 s et relit le jeton. L'attente d'un rafraîchissement concurrent est également limitée à 3 s.
5. Pour chaque création normale ou de test, l'API compte les sessions `Queued`, `Starting`, `Streaming` et `Stopping` par relais dans le stockage partagé. Elle choisit le minimum, puis la première adresse par ordre alphabétique en cas d'égalité. **Un seul poste reste réservable à la fois.** Quand il est libre, les charges sont donc normalement nulles et le même relais peut être choisi à chaque fois.

La colonne existante `relay_base_url` fixe le relais pour toute la session. Si `R` est cette origine et `P` le chemin `session-<32 chiffres hexadécimaux>`, la mission OBS contient `R/P/whip`. La réponse de `GET /api/public/sessions/{id}` fournit la page `readUrl` (`R/P`), le point de lecture `whepUrl` (`R/P/whep`) et `qrUrl` (`/api/public/sessions/{id}/qr.svg`). **Le QR encode la page de lecture MediaMTX**. Le lecteur mobile intégré vérifie l'origine dans `relays` de `/api/public/config` et la CSP limite les cadres à ces mêmes origines et au site. Le champ historique `relay` contient la première origine ou `null` si la liste est vide.

### Accès et limites

| Compte dans `lol` | Portée et droits de [rbac.yaml](../k8s/rbac.yaml) |
| --- | --- |
| `relay` | Le ClusterRole `lol-node-reader` autorise `get` sur un nœud nommé du cluster. Le jeton et le certificat sont montés uniquement dans les conteneurs d'initialisation de MediaMTX et Caddy. |
| `api` | Même droit sur les nœuds, plus `get` et `list` sur les pods dans `lol` via le Role `pod-reader`. |

Le compte de déploiement doit pouvoir créer ces rôles et leurs liaisons. Aucun des deux comptes applicatifs ne peut lister les nœuds ou lire les Secrets via ces rôles. Vérifier en séance que le certificat de l'API couvre [le nom DNS interne utilisé](https://kubernetes.io/docs/tasks/run-application/access-api-from-pod/#directly-accessing-the-rest-api).

- Le pool du TP comporte initialement un seul worker. Après un changement de taille, relancer la configuration hors diffusion pour ajuster les réplicas. Un simple ajout peut aussi être suivi de `.\scripts\kubectl.ps1 scale deployment/mediamtx --replicas=2 -n lol` pour deux workers. Le HPA pilote uniquement l'API. Si le worker du site disparaît, recalculer `APP_DOMAIN` et mettre à jour l'adresse utilisée par l'agent.
- Sur un cluster qui héberge encore l'ancien **Deployment** Caddy, le retirer hors diffusion avant d'appliquer le DaemonSet pour libérer 80 et 443. La reconfiguration redémarre les pods. Le mode `Recreate` interrompt les flux et les certificats Caddy en `emptyDir` doivent être réémis après remplacement du pod.
- La sonde TCP 8889 indique que MediaMTX écoute. L'obtention du certificat, le routage local par Cilium et le passage du média en 8189 restent à contrôler. Si aucun relais n'est prêt, la création renvoie HTTP 409 avec « Aucun relais vidéo prêt » sans réserver le poste. Si la découverte échoue, la configuration publique renvoie une liste vide. Les missions enregistrées et la commande d'arrêt restent accessibles. Une session en cours ne migre pas automatiquement.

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

# 3. Image du web avec découverte des relais, tag distinct du TP du 4 décembre
[System.Net.NetworkCredential]::new('', (Read-Host 'Secret key Scaleway' -AsSecureString)).Password | docker login rg.fr-par.scw.cloud -u nologin --password-stdin
$image = 'rg.fr-par.scw.cloud/lol-EQUIPE/lol-watch-web:tp24'
docker build -t $image .
docker push $image

# 4. Configuration, secrets et manifestes (pages 21 à 24)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\configure-k8s.ps1 -DatabaseHost DB_HOST -Image $image
.\scripts\kubectl.ps1 get pods -n lol -o wide
.\scripts\kubectl.ps1 rollout status deployment/mediamtx -n lol --timeout=3m
.\scripts\kubectl.ps1 rollout status daemonset/caddy -n lol --timeout=3m
```

### Validation OBS et téléphone (page 24)

1. Comparer les sorties de `get nodes -o wide` et `get pods -n lol -o wide`. Attendre un MediaMTX prêt par worker et un Caddy sur chacun. Vérifier les origines de `https://app.IP.sslip.io/api/public/config` et le certificat de chaque domaine vidéo.
2. Lancer l'agent avec `--server https://app.IP.sslip.io`, ouvrir une session et attendre « Diffusion en cours ». Comparer l'hôte et le chemin de publication OBS à `readUrl` et `whepUrl` de la session, sans recopier la clé de publication.
3. Scanner le QR en 4G. Vérifier que le navigateur ouvre `readUrl` et lit la vidéo et le son de cette session. Essayer aussi le lien **Lecteur mobile**, puis arrêter depuis le site.
4. Avec deux workers, vérifier aussi le second relais. Sur le cluster de TP, hors diffusion, on peut temporairement limiter le Deployment MediaMTX à un réplica sur le second worker avec un `nodeSelector` sur `kubernetes.io/hostname`. Attendre l'expiration du cache et vérifier que seule son origine est proposée. Refaire le parcours, arrêter, puis retirer le sélecteur temporaire et rétablir les deux réplicas. Consigner le worker, l'origine, l'heure et le résultat.

## Supervision : Prometheus et Grafana

Après les étapes 1 à 4, rester à la racine du dépôt. Dans le **terminal 1**, installer ou mettre à jour les deux releases en une commande. Utiliser le kubeconfig du TP avec les droits de création des rôles de cluster. Le script crée le namespace dédié `monitoring` et refuse de modifier ou de supprimer un namespace existant sans le label `lol-watch-monitoring=true`.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\install-monitoring.ps1
```

Saisir un mot de passe Grafana dédié de **16 caractères minimum** à l'invite masquée. Le script crée le namespace et le Secret `grafana-admin` (clés `admin-user` et `admin-password`) par l'entrée standard de kubectl. Helm reçoit le nom du Secret et son numéro de version Kubernetes. Une modification du Secret entraîne le remplacement du pod Grafana pour appliquer les nouveaux identifiants.

Le script utilise [Helm 3.22.2](https://hub.docker.com/r/alpine/helm/tags) dans Docker et attend jusqu'à 8 minutes par chart. Les dépôts et leurs index restent dans les volumes Docker locaux `lol-watch-helm-config` et `lol-watch-helm-cache` entre les appels. Le kubeconfig et [les fichiers de valeurs](../k8s/monitoring/) sont montés en lecture seule.

| Release et chart épinglé | Service interne dans `monitoring` | Rôle |
| --- | --- | --- |
| `prometheus` · [prometheus-community/prometheus 31.2.0](https://github.com/prometheus-community/helm-charts/releases/tag/prometheus-31.2.0) | `prometheus-server:80` | Collecte toutes les 15 s, rétention de 6 h. Alertmanager et Pushgateway désactivés. |
| `grafana` · [grafana/grafana 15.0.0](https://github.com/grafana-community/helm-charts/releases/tag/grafana-15.0.0) | `grafana:80` vers le port 3000 du pod | Source Prometheus et tableau de bord provisionnés par le chart du [dépôt communautaire](https://grafana-community.github.io/helm-charts/). |

Dans le **terminal 2**, lancer la redirection et la garder ouverte pendant le test.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\grafana.ps1
```

Ouvrir [Grafana sur localhost](http://localhost:3000), se connecter avec `admin` et ouvrir [LoL Watch — API et relais](http://localhost:3000/d/lol-watch/lol-watch-api-et-relais). Le Service est de type `ClusterIP`, sans Ingress. Docker publie uniquement `127.0.0.1:3000` sur le poste. L'écoute sur `0.0.0.0` se limite au conteneur de redirection. **Ctrl+C** ferme l'accès. Relancer la commande si le pod Grafana est remplacé.

Avant la charge, contrôler les pods, les services et l'absence de PVC dans le terminal 1.

```powershell
.\scripts\kubectl.ps1 get pods,svc,pvc -n monitoring
```

- **Collecte** — Le panneau `up` indique le dernier résultat par cible (1 en cas de succès, 0 en cas d'échec). Vérifier Prometheus, kube-state-metrics, node-exporter et `kubelet-resource`. Une cible absente du panneau peut ne pas avoir été découverte.
- **Relais** — Les annotations de [MediaMTX](../k8s/mediamtx.yaml) annoncent `/metrics` sur le port 9998 du pod. MediaMTX 1.21.3 soumet l'action `metrics` à l'authentification : elle est exclue (`authHTTPExclude`) pour que Prometheus la lise sans passer par l'API. Le port 9998 n'est pas publié sur le worker, il reste joignable seulement depuis le cluster. L'état de collecte ne mesure pas la disponibilité du flux vidéo.
- **API** — kube-state-metrics suit les Deployments et les HPA de `lol`. Le nombre de pods observés inclut les pods en cours de démarrage. Le panneau des réplicas désirés reste vide avant la création du HPA. Le CPU par pod utilise [les compteurs du kubelet](https://kubernetes.io/docs/reference/instrumentation/metrics/#container_cpu_usage_seconds_total) sur `/metrics/resource` et demande plusieurs échantillons. Attendre une minute.
- **Capacité** — Sur le worker de 3 vCPU et 4 Go, les conteneurs permanents de supervision demandent au total 245 mCPU et 400 Mi de mémoire, avec des limites cumulées de 1 050 mCPU et 1 104 Mi. Six pods API demandent 600 mCPU et 768 Mi. Prévoir aussi le système, Caddy et MediaMTX. Surveiller la colonne `RESTARTS` de `get pods` et relever la consommation avec `.\scripts\kubectl.ps1 top pods -n monitoring` une fois Metrics Server disponible.
- **Aucune persistance dans le cluster** — Faute de droit Block Storage, Prometheus et Grafana utilisent `emptyDir`. Le remplacement du pod concerné efface son historique ou les modifications locales de Grafana. Le tableau de bord livré est recréé. La désinstallation ou la suppression du cluster efface toutes les données de supervision. Conserver les observations nécessaires avant de supprimer les ressources.

## Prochaine séance : autoscaling et test de charge (pages 26-27)

Garder Grafana ouvert dans le navigateur et la redirection active dans le terminal 2. Le HPA reçoit le CPU de **Metrics Server**. Prometheus sert à comparer les mesures et les réplicas pendant le test.

```powershell
# 1. Terminal 1, métriques (page 26). Kapsule fournit normalement Metrics Server.
.\scripts\kubectl.ps1 top pods -n lol
#    Si « Metrics API not available » : installer Metrics Server
#    .\scripts\kubectl.ps1 apply -f https://github.com/kubernetes-sigs/metrics-server/releases/download/v0.8.0/components.yaml

# 2. HPA + route de charge (page 27) : la route /api/public/load n'existe qu'avec -WithLoadTest
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\configure-k8s.ps1 -DatabaseHost DB_HOST -Image $image -WithAutoscaling -WithLoadTest
.\scripts\kubectl.ps1 rollout status deployment/api -n lol --timeout=3m
# Attendre une valeur CPU à la place de <unknown> avant de lancer la charge.
.\scripts\kubectl.ps1 get hpa -n lol          # attendu : TARGETS cpu: x%/60%, MINPODS 1, MAXPODS 6

# 3. Terminal 3, observations datées toutes les 15 s (aussi dans .tools\hpa-observations.log)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\watch-hpa.ps1 -Minutes 12

# 4. Terminal 1, Grafana ouvert, charge k6 (1 min à 5, 3 min à 20 utilisateurs, puis arrêt)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\k6.ps1 -Url https://app.IP.sslip.io/api/public/load

# 5. Après observation du retour à 1 pod, désactiver la route de charge (le HPA reste)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\configure-k8s.ps1 -DatabaseHost DB_HOST -Image $image -WithAutoscaling
```

Attendu (page 27, « deux observations datées ») : pendant la charge, CPU au-dessus de 60 % et réplicas qui montent jusqu'à 6 au plus ; après l'arrêt, retour à 1 pod. Le retour est lent : le HPA attend par défaut **5 minutes** de stabilisation avant de réduire. Noter l'heure de fin de k6 et celle du retour à 1 pod (délai demandé page 27).

Dans Grafana, comparer les réplicas demandés et observés. La ligne à 60 mCPU correspond à 60 % des 100 mCPU demandés par pod. Le HPA raisonne sur une moyenne entre pods. Les courbes par pod sont lissées sur une minute et peuvent différer de `kubectl get hpa`. Reconfigurer l'application relance ses pods, d'où l'intérêt de terminer les observations avant l'étape 5.

Choix :

- Route `/api/public/load` : calcul local borné (100 000 SHA-256, environ 35 ms de CPU), sans appel à Riot, sans paramètre ni stockage. Elle échappe à la limite de 120 requêtes/min (k6 part d'une seule adresse) et n'existe que si `LOAD_TEST_ROUTE=true`.
- Le Deployment `api` ne fixe plus `replicas` : le HPA le pilote sans être réécrit à chaque déploiement (page 26).
- k6 1.4.2 dans Docker (`grafana/k6`), comme Terraform et kubectl.
- Sessions dans PostgreSQL : les pods ajoutés par le HPA servent les mêmes sessions.

Vérifié le 4 décembre 2026 : test web (route absente par défaut, présente et non limitée avec `LOAD_TEST_ROUTE`), mesure de la route (35 ms sur 1 CPU), essai k6 de 10 s contre une instance locale (277 requêtes, 100 % de réussite, CPU saturé), manifestes valides.

## Second plan et suppression

Dans le terminal 1, conserver le résultat du second plan. Vérifier l'absence de dérive (`No changes`) avant la suppression.

```powershell
.\scripts\terraform-scaleway.ps1 -Module kapsule plan
```

Conserver les relevés du test, puis fermer la redirection avec Ctrl+C dans le terminal 2. La commande `-Uninstall` retire les deux releases Helm, leurs rôles, le namespace dédié avec son Secret et les deux volumes Docker locaux de Helm. Elle peut aussi servir à retirer uniquement la supervision en gardant le cluster.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\install-monitoring.ps1 -Uninstall
.\scripts\terraform-scaleway.ps1 -Module kapsule plan -destroy -out=suppression.tfplan
# Relire le plan et vérifier les 6 ressources de l'équipe avant de poursuivre.
.\scripts\terraform-scaleway.ps1 -Module kapsule apply suppression.tfplan
.\scripts\terraform-scaleway.ps1 -Module kapsule state list
docker logout rg.fr-par.scw.cloud
```

Une fois `state list` vide, effacer `.tools\kubeconfig-lol.yaml` et les fichiers `.tfplan` du TP.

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
