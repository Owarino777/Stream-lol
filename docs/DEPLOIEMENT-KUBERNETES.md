# Kubernetes Kapsule (PDF « infra 3 - K8S », pages 18 à 40)

Les clusters des [4 décembre](#séance-du-4-décembre-2026) et [14 décembre 2026](#séance-du-14-décembre-2026) ont été supprimés. **Pages 28 à 40 préparées et vérifiées hors ligne, à exécuter sur Kapsule.** Le [bilan des contrôles](#contrôles-hors-cluster-du-14-décembre) détaille les résultats obtenus avec Docker. Les durées de la procédure sont des estimations.

Pour la prochaine séance, suivre la [procédure](#procédure) depuis la racine du dépôt. Prévoir le coût et le quota de **trois DEV1-M** même si un seul démarre. Le HPA (Horizontal Pod Autoscaler) ajuste le nombre de pods. Kapsule ajuste le nombre de workers quand les pods ne peuvent plus être placés.

| Élément | Page | Contenu |
| --- | --- | --- |
| `infra-kapsule/` | 19, 20, 22, 39 | Terraform à state séparé : réseau privé `pn-EQUIPE`, cluster `lol-EQUIPE` (Kubernetes 1.37.4 ; 1.37.2 refusée par Scaleway le 14 décembre, cilium), pool `workers-EQUIPE` (1 à 3 DEV1-M, autoscaling, disque local, IP publique), **PostgreSQL** `lol-db-EQUIPE` (DB-DEV-S, réseau privé uniquement), registre privé `lol-EQUIPE`. |
| `k8s/api.yaml` | 21-22 | Deployment `api` (port 8080, sonde `/health`, requests 100m/128Mi), Service NodePort 30080. |
| `k8s/mediamtx.yaml` | 23–24 | Relais MediaMTX (Recreate, hostPort 8889/TCP et 8189/UDP+TCP, anti-affinité par nœud, métriques 9998) et Service interne. |
| `k8s/caddy.yaml` | 24 | DaemonSet Caddy en hostPort 80/443, signalisation HTTPS vers le relais du même worker. |
| `k8s/rbac.yaml` | 24 | Comptes de service `relay` et `api`, rôles et liaisons pour la découverte. |
| `k8s/hpa-api.yaml` | 26 | HPA 1 à 6 pods, cible CPU 60 %. |
| `scripts/kubectl.ps1` | 20 | kubectl 1.37 dans Docker, kubeconfig monté en lecture seule. |
| `scripts/configure-k8s.ps1` | 20–37 | IP du site, nombre de relais, ConfigMap, Secrets (saisie masquée, entrée standard uniquement), manifestes. |
| [install-monitoring.ps1](../scripts/install-monitoring.ps1) et [valeurs Helm](../k8s/monitoring/) | 28–36 | Opérateur, Prometheus, Grafana et Prometheus Adapter dans `obs`. |
| [PodMonitor](../k8s/podmonitor.yaml) et [PrometheusRule](../k8s/debit.yaml) | 30–34 | Collecte de chaque relais et débit en bit/s par pod. |
| [HPA vidéo](../k8s/hpa-video.yaml) | 37–39 | 1 à 3 relais, cible moyenne de 4 Mbit/s, réduction désactivée. |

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

Le 4 décembre, le temps a manqué pour le second plan, le HPA et le test de charge des pages 26 et 27.

## Séance du 14 décembre 2026

De 13 h 55 à 15 h 55, pages 19 à 27. Coût estimé à environ 0,10 €.

| Étape | Résultat |
| --- | --- |
| Version Kubernetes | Scaleway a refusé la version 1.37.2 et proposé les versions 1.35.12, 1.36.8 et 1.37.4. Le cluster a été créé en version 1.37.4. |
| `apply` | 3 ressources créées d'abord (réseau privé, registre et PostgreSQL), puis 3 après correction de la version (cluster, pool et règles du pare-feu). Worker DEV1-M `Ready`. Kubeconfig extrait du state local. |
| Relais et Caddy | Dans les `initContainers`, `kubectl` 1.37 de l'image `alpine/k8s` tentait de joindre `localhost:8080`. L'initialisation échouait. Un kubeconfig explicite, sans secret intégré, utilise le jeton et l'autorité de certification du compte de service. Après correction, `api`, `mediamtx` et `caddy` étaient `Ready`. |
| Découverte et HTTPS | `/api/public/config` a renvoyé le relais découvert. Certificats `app` et `video` valides. Directive CSP `frame-src` correcte. |
| Page 24 · Publication | Trois publications OBS (H264 + Opus) ont suivi le chemin `https://video.<IP>.sslip.io` → Caddy → MediaMTX du worker. |
| Page 24 · Téléphone | **Lecture sur téléphone non validée.** Le lancement du spectateur LoL échoue depuis le patch 16.24. [L'observation est réservée aux amis](DEPANNAGE.md). Le correctif de l'agent est prêt à tester. Refaire la lecture en séance. |
| Supervision | Ancienne installation `prometheus` et `grafana` dans `monitoring`. 4 pods `Running`, 0 PVC. Grafana accessible en local, tableau de bord affiché. Installation retirée en fin de séance. |
| Page 26 · HPA `api` | Metrics Server présent. `kubectl top` a fonctionné. Premier relevé CPU de 249 % pour une cible de 60 %. Le pic de démarrage de .NET a suffi pour passer à 5 puis 6 pods **avant toute charge**. |
| Page 27 · k6 1.4.2 | Sur `/api/public/load`, la charge a commencé vers 15 h 30 et a pris fin vers 15 h 34 min 30 s. 2 883 requêtes, 0 échec. Médiane de 719 ms et p95 de 2,2 s. |
| Page 27 · CPU | De 409 à 443 % pour une cible de 60 %. Le HPA était déjà au maximum de 6 pods. Les 3 vCPU du worker étaient saturés. |
| Second plan | `No changes`. |
| Suppression | Le cluster a été détruit juste après l'essai, sans désactivation séparée de la route de charge. 6 ressources détruites, `state list` vide. `docker logout` exécuté. Kubeconfig, plans et sauvegarde du state effacés. |

### Relevés du HPA le 14 décembre

[watch-hpa.ps1](../scripts/watch-hpa.ps1) a enregistré les observations suivantes.

| Heure | Observation |
| --- | --- |
| 15:29:11 | Avant k6, 6 pods à 23 % de CPU. |
| 15:31:21 | Pendant k6, 6 pods à 438 % de CPU. |
| 15:34:38 | Après k6, CPU à 21 %. |
| 15:39:49 | 3 pods. |
| 15:42:42 | 2 pods. |
| 15:47:20 | 1 pod `Ready`. |

Le retour au minimum a pris environ 13 min après la fin de k6. La réduction s'est faite par paliers, avec une fenêtre de stabilisation de 5 min.

### Spectateur à 16 h 01, hors cloud

En partie ARAM (file 450), la présence du joueur contenait `lol.spectatorKey` (24 caractères) et `lol.gameId`. Les deux champs étaient absents hors partie. Le champ `lol.spectatorKey` recherché par l'agent existe donc bien. Validé le 14 décembre à 16 h 29 : l'agent a lu la clé dans la présence d'un ami en partie (file 2400), lancé le jeu avec `-SpectatorKey` et `-TargetPuuid`, et la carte s'est affichée 8 s plus tard (« Replay connection ready »).

À 16 h 42, en local (site et relais dans Docker, téléphone sur le même Wi-Fi), la chaîne complète a fonctionné : session web, agent, observation de l'ami, publication OBS, lecture sur le téléphone. La lecture sur téléphone par le relais d'un worker Kapsule reste à refaire en séance.

## Deux écarts au PDF, voulus

1. **HTTPS au lieu de `http://IP:8889` et `http://IP:30080`.** L'agent refuse d'envoyer le flux et ses clés vers une adresse publique en HTTP. Caddy fait comme sur la VM ; le média WebRTC passe toujours en direct par 8189. Le NodePort 30080 reste disponible pour le contrôle de la page 22.
2. **Disques locaux** (`l_ssd` pour le worker, `lssd` pour PostgreSQL) : le compte n'a pas le droit Block Storage.

## PostgreSQL et sessions partagées (page 22)

- Avec `DATABASE_URL`, l'application stocke les sessions dans PostgreSQL ; sans elle, dans le fichier JSON (VM). Même logique métier dans les deux cas.
- Chaque changement s'exécute dans une transaction derrière un verrou consultatif : deux pods ne livrent jamais la même mission à l'agent.
- La clé spectateur n'est conservée que jusqu'à la remise de la mission à l'agent, puis effacée.
- La colonne nullable `agent_id` est ajoutée au démarrage sans supprimer les sessions. Chaque lanceur réserve sa session dès la création. **Plusieurs postes peuvent diffuser en parallèle, avec une seule observation active par agent**, de la mise en attente à la confirmation de l’arrêt.
- L’administration peut mettre plusieurs sessions en attente. Le premier agent libre qui réclame une mission reçoit la plus ancienne session non attribuée. Un agent occupé continue de recevoir les ordres d’arrêt de ses propres sessions.
- Le plafond commun aux pods vaut **6 observations par défaut**. `configure-k8s.ps1 -MaxSessions 6` renseigne `MAX_ACTIVE_SESSIONS` dans `lol-config` (entier de 1 à 50). Les états `Queued`, `Starting`, `Streaming` et `Stopping` occupent chacun une place. La vérification sous verrou précède la recherche Riot et se répète à l’écriture. Un rejeu du même `requestId` retrouve sa session. À capacité atteinte, une nouvelle demande reçoit HTTP 409, y compris en mode test.
- Le plafond ne bloque jamais l’arrêt d’une observation active. Relancer un arrêt sur un ancien échec attribué à un agent le remet en `Stopping` et nécessite donc une place libre. Si cette opération est refusée, vérifier immédiatement OBS et le jeu sur le poste concerné.
- Un pod qui redémarre garde les sessions actives (les autres pods les servent toujours).
- Le mot de passe PostgreSQL est une **variable éphémère** transmise à `password_wo`. Le plan et le state ne le conservent pas. Les commandes manuelles le redemandent à l’`apply`. Le lanceur réutilise la saisie en mémoire.

## Un relais par worker (page 24)

**Publication OBS vérifiée sur un worker le 14 décembre.** La lecture sur téléphone et le choix entre plusieurs workers restent à tester en séance. Le QR testé le 4 décembre utilisait un seul relais fixe. La VM et Compose gardent ce fonctionnement par défaut avec `MEDIAMTX_PUBLIC_URL`.

### Du worker au téléphone

1. Lors de la configuration manuelle, [configure-k8s.ps1](../scripts/configure-k8s.ps1) compte les workers non cordonnés, hors plan de contrôle. Il retient l'IPv4 publique du plus ancien pour `APP_DOMAIN`. Le pool et le Deployment démarrent chacun à un exemplaire. Avec `-WithVideoAutoscaling`, seul le HPA vidéo pilote les réplicas. L'anti-affinité interdit deux relais sur le même worker. Le DaemonSet place un Caddy sur chaque worker.
2. Dans les deux pods, la Downward API fournit `spec.nodeName` à un conteneur d'initialisation. Celui-ci lit le nœud avec `kubectl get node`, prend sa première `ExternalIP` IPv4 et écrit la configuration dans un `emptyDir`. Sans cette adresse, l'initialisation échoue. MediaMTX annonce cette IP dans `webrtcAdditionalHosts` et accepte l'origine HTTPS du nœud dans `webrtcAllowOrigins`.
3. Le modèle commun `RELAY_URL_TEMPLATE=https://video-{ip}.sslip.io` donne à Caddy, MediaMTX et l'API la même origine. Chaque Caddy transmet la signalisation vidéo au Service `mediamtx`, en `internalTrafficPolicy: Local` : il atteint uniquement le relais de son propre worker. Le média WebRTC passe directement par 8189 UDP ou TCP. Seul le Caddy du worker du site demande également le certificat de `APP_DOMAIN` et relaie le web au Service `api`.
4. Avec `RELAY_DISCOVERY=kubernetes`, [l'annuaire](../src/LoLWatch.Web/Relays/) interroge `https://kubernetes.default.svc` avec le namespace, le jeton et l'autorité du compte de service. Il retient les pods `app=mediamtx` en phase `Running` avec `Ready=True`, puis retrouve chaque origine via `spec.nodeName` et l'IPv4 externe. Chaque pod API garde cette liste au plus 15 s. Le rafraîchissement dispose de 3 s et relit le jeton. L'attente d'un rafraîchissement concurrent est également limitée à 3 s.
5. Pour chaque création normale ou de test, l'API compte les sessions `Queued`, `Starting`, `Streaming` et `Stopping` par relais dans le stockage partagé. Elle choisit le minimum, puis la première adresse par ordre alphabétique en cas d'égalité. Avec deux relais prêts et une seule session active, la suivante est donc dirigée vers le relais libre.

La colonne `relay_base_url` fixe le relais pour toute la session. Si `R` est cette origine et `P` le chemin `session-<32 chiffres hexadécimaux>`, la mission OBS contient `R/P/whip`. La réponse de `GET /api/public/sessions/{id}` fournit `readUrl` (`R/P`), `whepUrl` (`R/P/whep`) et `qrUrl` (`/api/public/sessions/{id}/qr.svg`).

**Le QR encode `R/P` sur le domaine vidéo.** Pour cette page, Caddy sert le lecteur LoL Watch depuis l’API. Le téléphone échange l’offre et la réponse WebRTC avec MediaMTX sur `R/P/whep`. Le lien de secours `R/P/` ouvre le lecteur natif MediaMTX. Le site propose aussi `/player.html?session=…`. Pour cette page, la CSP autorise les connexions aux origines découvertes dans `relays` de `/api/public/config`. MediaMTX accepte les deux origines HTTPS du relais et du site (`APP_DOMAIN`). Le champ historique `relay` contient la première origine ou `null` si la liste est vide.

### Accès et limites

| Compte dans `lol` | Portée et droits de [rbac.yaml](../k8s/rbac.yaml) |
| --- | --- |
| `relay` | Le ClusterRole `lol-node-reader` autorise `get` sur un nœud nommé du cluster. Le jeton et le certificat sont montés uniquement dans les conteneurs d'initialisation de MediaMTX et Caddy. |
| `api` | Même droit sur les nœuds, plus `get` et `list` sur les pods dans `lol` via le Role `pod-reader`. |

Le compte de déploiement doit pouvoir créer ces rôles et leurs liaisons. Aucun des deux comptes applicatifs ne peut lister les nœuds ou lire les Secrets via ces rôles. Vérifier en séance que le certificat de l'API couvre [le nom DNS interne utilisé](https://kubernetes.io/docs/tasks/run-application/access-api-from-pod/#directly-accessing-the-rest-api).

- Le retour du HPA vidéo au mode manuel retire le HPA du projet et ajuste les relais au nombre de workers. Un HPA tiers en conflit bloque l'opération. À mode constant, la configuration conserve le nombre de réplicas. En mode manuel, après un changement de taille du pool, ajuster ce nombre hors diffusion. Si le worker du site disparaît, vérifier l'inventaire avant de changer de domaine et de reconfigurer les lanceurs.
- Sur un cluster qui héberge encore l'ancien **Deployment** Caddy, le retirer hors diffusion avant d'appliquer le DaemonSet pour libérer 80 et 443. Le mode `Recreate` de MediaMTX interrompt les flux lors d'un remplacement des relais. Les certificats Caddy en `emptyDir` doivent être réémis après remplacement du pod Caddy.
- La sonde TCP 8889 indique que MediaMTX écoute. Sur chaque nouveau worker, vérifier le certificat, le routage local par Cilium et le passage du média en 8189. Si aucun relais n'est prêt, la création renvoie HTTP 409 avec « Aucun relais vidéo prêt » sans réserver le poste. Si la découverte échoue, la configuration publique renvoie une liste vide. Les missions enregistrées et la commande d'arrêt restent accessibles. Une session en cours ne migre pas automatiquement.

## Procédure

### Séance en une commande

Sur Windows, utiliser une copie Git du projet avec Docker Desktop en mode Linux et les droits du TP sur Kapsule, le VPC, PostgreSQL, le registre et le pare-feu. Remplir `infra-kapsule/terraform.tfvars` à partir de [l’exemple](../infra-kapsule/terraform.tfvars.example), sans clé. Vérifier le projet, l’équipe, la région et le state local avant de commencer. Garder ce dossier sur le même poste jusqu’à la suppression.

**Démarrage.** Double-cliquer sur [demarrer-seance.cmd](../demarrer-seance.cmd) ou exécuter `.\demarrer-seance.cmd` à la racine. Prévoir environ 20 minutes. Le budget indicatif du TP est de 0,05 €/h, jusqu’à 0,10 €/h avec trois workers. **L’expiration du code ne supprime aucune ressource.**

Si le state local contient le cluster et que le Deployment `lol/api` existe, le lanceur propose d’abord « Le cluster tourne déjà. Utiliser mettre-a-jour.cmd (sans coupure) ? (O/N) ». **O** lance la [mise à jour](#mettre-à-jour-pendant-une-séance) et quitte le démarrage. **N** reprend la création complète ci-dessous, avec avertissement de coupure et renouvellement du code invité.

1. Saisir une fois les deux clés Scaleway, le mot de passe PostgreSQL (16 à 128 caractères avec majuscule, minuscule, chiffre et `-` ou `_`), la clé Riot et le mot de passe Grafana (16 caractères minimum). Garder les identifiants Scaleway et le mot de passe PostgreSQL pour la suppression. Répondre **O** pour générer les trois jetons applicatifs ou **N** pour saisir `ADMIN_TOKEN`, `AGENT_TOKEN` et `MEDIAMTX_PUBLISH_TOKEN` différents.
2. Relire le plan affiché. Sur un état initial vide, attendre six créations pour la bonne équipe et aucune suppression. À « Créer ces ressources ? (O/N) », seul **O** applique `creation.tfplan`. **N** arrête le lancement avant la création.
3. Le script extrait le kubeconfig du state local, attend les workers prêts et publie l’image `lol-watch-web:sAAAAMMJJ-<sha court>` du répertoire de travail. Le tag identifie le commit courant, y compris si des modifications locales restent à intégrer. La connexion au registre passe par un [gestionnaire d’identifiants Docker](https://docs.docker.com/reference/cli/docker/login/#credential-helper-protocol) dédié. Il ignore la demande de stockage et fournit la clé au seul registre de cette séance pendant le push.
4. Le script active le HPA de l’API sans route de charge, attend les déploiements, installe la supervision, active le HPA vidéo, puis vérifie `/health` en HTTPS. Après renouvellement de l’accès invité et déploiement de l’API, transmettre **le code invité** en privé dans les 120 secondes. Si les jetons ont été générés, appuyer ensuite sur Entrée pour copier **le jeton administrateur** et le coller sur le site. Ne jamais le transmettre au groupe. Chaque copie est exclue de l’historique et de la synchronisation Windows et s’efface après 120 secondes si elle est encore en place.
5. Ouvrir les trois adresses HTTPS affichées. Vérifier le compteur de l’administration du site, le tableau de bord Grafana et les cibles Prometheus. Les deux outils de supervision utilisent `admin` et le mot de passe Grafana. Les tunnels locaux restent facultatifs (pages 29 et 32).

**Fin de séance.** Arrêter les observations avec **S**, fermer les redirections et lancer [terminer-seance.cmd](../terminer-seance.cmd) ou `.\terminer-seance.cmd`. Le faire aussi après une création interrompue, même si le site ne répond pas. Les deux clés Scaleway et le mot de passe PostgreSQL sont demandés une fois.

Le lanceur retire la supervision **avant** le plan de suppression si le cluster du state répond. Si le cluster manque ou ne répond plus, il poursuit avec Terraform. Relire `suppression.tfplan` puis répondre à « Supprimer ces ressources ? (O/N) ». **N** conserve les ressources Terraform et leur facturation éventuelle. La supervision peut déjà être retirée. **O** applique le plan. Attendre « State Terraform vide » et « Séance terminée ». Le nettoyage retire le kubeconfig, les deux plans de la séance et `terraform.tfstate.backup`, puis déconnecte le registre. Il conserve le state courant. En cas d’alerte, garder tous les fichiers, vérifier l’inventaire et relancer la suppression. Si la supervision n’a pas pu être retirée, contrôler aussi les volumes Helm locaux.

**Répétition hors ligne.** Les commandes suivantes emploient des données factices et vérifient les arguments sans écrire le kubeconfig, les plans ou le presse-papiers. Ajouter `-ReponseSimulation N` pour contrôler un refus. Pour vérifier ensemble le démarrage, le retrait du Secret et les règles de Caddy sans Docker, utiliser `.\scripts\test-kapsule-offline.ps1 -Check Simulation`. La validation par Caddy lui-même fait partie de `-Check Manifests` et utilise Docker.

```powershell
.\scripts\demarrer-seance.ps1 -Simulation
.\scripts\terminer-seance.ps1 -Simulation
.\scripts\terminer-seance.ps1 -Simulation -ClusterAbsentSimulation
```

Pour simuler une saisie manuelle des trois jetons, ajouter `-GenerationSimulation N` au démarrage. Deux scénarios doivent sortir en erreur avec le code 1. Au démarrage, `-Simulation -EchecApplySimulation` doit rappeler de supprimer les ressources. À la fin, `-Simulation -StateNonVideSimulation` doit afficher une alerte rouge et conserver les fichiers locaux.

Les étapes manuelles des pages 19 à 40 restent disponibles ci-dessous pour le cours. Après un démarrage automatique, passer directement aux contrôles de la séance.

### Mettre à jour pendant une séance

Sur le poste de la séance, vérifier que `.tools\kubeconfig-lol.yaml` désigne le bon cluster et que Docker Desktop fonctionne en mode Linux. Laisser OBS, les lanceurs et les lecteurs ouverts. Depuis la racine du dépôt, lancer [mettre-a-jour.cmd](../mettre-a-jour.cmd).

```powershell
.\mettre-a-jour.cmd
```

Le lanceur affiche les composants concernés puis les identifiants et états des diffusions. Il interroge `GET /api/admin/sessions` en HTTPS avec le jeton administrateur de `lol-secrets`. Il vérifie d’abord que l’IP du site appartient encore au cluster. Si la lecture échoue, l’opération s’arrête. Vérifier le kubeconfig, le domaine, le certificat et la disponibilité du site.

| Changement détecté | Effet attendu |
| --- | --- |
| Aucun | « Aucun redémarrage nécessaire ». Les pods et le nombre de relais restent en place. |
| Site ou API | Kubernetes prépare un nouveau pod, attend la sonde `/health` puis retire l’ancien. Prévoir la capacité d’un pod supplémentaire (`maxSurge: 1`, `maxUnavailable: 0`). PostgreSQL conserve les sessions. |
| Caddy | Les lecteurs déjà connectés continuent en WebRTC direct sur 8189. Les nouveaux chargements de page et la signalisation HTTPS peuvent attendre quelques secondes, davantage si la réémission du certificat tarde. |
| Supervision | Le tableau de bord est comparé séparément. Helm compare les valeurs de `mon` et `adapt` aux valeurs déployées et met à jour uniquement les releases concernées. Grafana réutilise `obs/grafana-admin`. Le hachage Prometheus est conservé. Si la supervision est absente, elle reste absente. |
| Configuration ou image de MediaMTX | Les ports hôte imposent le remplacement des relais. Avec au moins une session `Starting`, `Streaming` ou `Stopping`, arrêt avec le code 1 avant construction, publication ou écriture dans le cluster. Une session `Queued` seule ne bloque pas. |

**En cas de blocage MediaMTX**, attendre la fin des diffusions puis relancer la commande. Si la coupure de toutes les diffusions est explicitement acceptée, exécuter `.\mettre-a-jour.cmd -AccepterCoupure`. Cette option ne contourne pas une erreur de lecture. En cas de remplacement prévu, les sessions sont contrôlées une seconde fois après la publication de l’image, avant la première écriture dans le cluster. Éviter de démarrer une observation pendant cette intervention.

Le [script de mise à jour](../scripts/mettre-a-jour.ps1) construit l’image à partir des fichiers du **commit Git courant** avec le tag `sAAAAMMJJ-<sha court>`. Les modifications locales non commitées du site sont exclues de l’image. Les manifestes et les valeurs Helm proviennent du répertoire de travail. Le registre est celui de l’image API en service. La clé de `lol/scw-registry` passe par l’entrée standard de la connexion Docker avec le gestionnaire d’identifiants de séance. Elle doit autoriser la publication.

La mise à jour conserve les données de `lol-config`, `lol-secrets` et `scw-registry`, les deux options de HPA, le mode test, la route de charge et le plafond de sessions. Elle ne lance pas Terraform, ne demande aucune clé et laisse le presse-papiers intact. **Le code invité et les jetons restent valides jusqu’à leur échéance initiale.** Le HPA vidéo est réappliqué côté serveur sans suppression ni `scale`.

Chaque modèle de pod porte une empreinte `lol-watch/config-hash` calculée sur ses propres entrées, dont les images, les fichiers de configuration et les clés utilisées. Les valeurs des Secrets et leurs empreintes individuelles ne sont jamais affichées. Sur un ancien déploiement sans annotation, le script compare d’abord le modèle et les fichiers montés par une simulation côté serveur. Si rien ne change, il reporte l’ajout de l’annotation au prochain remplacement utile.

Attendre « Mise à jour terminée » après le suivi des composants remplacés et le contrôle HTTPS de `/health`. Vérifier sur le téléphone que la même session est toujours lue et sur le lanceur qu’aucun nouveau code n’est demandé. Si l’attente échoue, contrôler les pods et les événements avant de relancer la mise à jour. Un échec après application peut laisser un déploiement en cours.

**Répétition hors ligne** avec les données fictives de trois diffusions actives

```powershell
.\mettre-a-jour.cmd -Simulation
.\mettre-a-jour.cmd -Simulation -ApiModifieeSimulation -CaddyModifieSimulation
.\mettre-a-jour.cmd -Simulation -MediaMTXModifieSimulation  # code 1 attendu
.\mettre-a-jour.cmd -Simulation -MediaMTXModifieSimulation -AccepterCoupure
.\demarrer-seance.cmd -Simulation -ClusterPresentSimulation
.\scripts\test-kapsule-offline.ps1 -Check Simulation
```

### Page 28 · Créer l'infrastructure et déployer l'application · 10 à 20 min

Sur le projet de l'équipe, prévoir les droits Kapsule, VPC, base de données, registre et règles du groupe de sécurité, Docker Desktop et un mot de passe PostgreSQL de 16 à 128 caractères (lettres, chiffres, tirets ou underscores, au moins une majuscule, une minuscule, un chiffre et un tiret ou underscore). Compléter `infra-kapsule/terraform.tfvars` d'après l'exemple, sans clé. Avant toute création, vérifier que les éventuels fichiers locaux de plan, d'état et de configuration appartiennent au bon TP. En cas de doute sur l'état ou le verrou, s'arrêter pour le rapprocher de l'inventaire de l'équipe.

```powershell
.\scripts\terraform-scaleway.ps1 -Module kapsule init
.\scripts\terraform-scaleway.ps1 -Module kapsule state list
.\scripts\terraform-scaleway.ps1 -Module kapsule plan -out=creation-p40.tfplan
.\scripts\terraform-scaleway.ps1 -Module kapsule show creation-p40.tfplan
# Apres validation du plan de creation par l'enseignant uniquement
.\scripts\terraform-scaleway.ps1 -Module kapsule apply creation-p40.tfplan
.\scripts\terraform-scaleway.ps1 -Module kapsule output
```

**À valider.** Sur un état initial vide, le plan prévoit six créations et aucune suppression. Le pool démarre à un DEV1-M. Relever `db_host`, `registry_endpoint` et `pool_nodes`. Télécharger le nouveau kubeconfig du cluster dans `.tools\kubeconfig-lol.yaml`. Remplacer `EQUIPE`, `DB_HOST` et les adresses d'exemple dans les commandes suivantes.

```powershell
.\scripts\kubectl.ps1 get nodes -o wide
[System.Net.NetworkCredential]::new('', (Read-Host 'Secret key Scaleway' -AsSecureString)).Password | docker login rg.fr-par.scw.cloud -u nologin --password-stdin
$image = 'rg.fr-par.scw.cloud/lol-EQUIPE/lol-watch-web:tp40'
docker build -t $image .
docker push $image
.\scripts\configure-k8s.ps1 -DatabaseHost DB_HOST -Image $image
.\scripts\kubectl.ps1 rollout status deployment/api -n lol --timeout=3m
.\scripts\kubectl.ps1 rollout status deployment/mediamtx -n lol --timeout=3m
.\scripts\kubectl.ps1 rollout status daemonset/caddy -n lol --timeout=3m
.\scripts\kubectl.ps1 get pods -n lol -o wide
```

**À valider.** Le worker possède une IPv4 publique. Un pod API, un relais et Caddy sont prêts dans `lol`. Pour une séance entièrement sans LoL, ajouter `-TestStreamOnly` à chaque appel de configuration jusqu'à la fin des essais. Cette option dispense de clé Riot. Utiliser les mêmes jetons d'application et le même mot de passe PostgreSQL à chaque saisie masquée. Pour une mise à jour à options constantes pendant une diffusion, utiliser `mettre-a-jour.cmd`.

### Donner l'accès à l'enseignant

Après `configure-k8s.ps1` et les trois contrôles de déploiement, vérifier `https://app-IP.sslip.io/health` et la présence d’un relais prêt dans `/api/public/config`. Pour observer un ami, utiliser le mode normal avec une clé Riot valide. Déployer l’image et les lanceurs de la même version.

```powershell
.\scripts\access-code.ps1
```

Depuis Windows, envoyer le contenu du presse-papiers à l’enseignant par un canal privé avec le [guide de démarrage](INSTALLATION-PROF.md). Le script lit le domaine dans `lol-config` et uniquement la clé de publication dans `lol-secrets`. Il crée une nouvelle clé invitée aléatoire de 32 caractères, applique `lol-guest` par l’entrée standard de kubectl, redémarre uniquement `deployment/api` et attend la fin du déploiement. **Chaque renouvellement révoque le code précédent pour tout le groupe.** En cas de déploiement interrompu, vérifier les pods et relancer le script.

Le code `LOLWATCH2-` contient `server`, `agentToken` invité, `publishToken` et `expiresAt`. L’encodage Base64Url est réversible. Ne jamais le placer dans une commande, un rapport ou une capture. La copie protégée s’efface au bout de 120 secondes. Le lanceur lit encore les anciens codes `LOLWATCH1-`. **Renouveler les jetons avant de réutiliser un environnement dont l’ancien code a été partagé**, car la clé personnelle `AGENT_TOKEN` reste permanente.

La durée est de **4 h** à partir de la génération. `-Heures` accepte 1 à 12. L’API vérifie en UTC la paire facultative `GUEST_AGENT_TOKEN` et `GUEST_AGENT_EXPIRES_AT` du Secret. Sans cette paire, aucun accès invité. Dès l’échéance, le serveur refuse les nouvelles observations avec HTTP 401 et `guest_expired`. Une diffusion continue. Pendant 30 minutes, le lanceur titulaire peut encore demander et confirmer l’arrêt. Si une demande est encore en file, aucun démarrage ne sera envoyé avec le code expiré. Libérer sa place avec **S**. Garder le même lanceur ouvert et arrêter avant de changer de code, de redéployer ou de détruire le cluster.

La clé de publication reste commune. Pour `session-…`, MediaMTX exige également une session en démarrage, diffusion ou arrêt sur ce chemin. Le chemin spécial `test`, utilisé lors de la vérification initiale du lanceur, accepte la clé de publication seule. Renouveler cette clé si le code a été divulgué.

### Validation OBS et téléphone (page 24)

**Durée estimée de 3 à 5 min.** Refaire la lecture sur téléphone hors HPA vidéo, avant de reconfigurer le site.

1. Comparer les sorties de `get nodes -o wide` et `get pods -n lol -o wide`. Attendre un MediaMTX prêt par worker et un Caddy sur chacun. Vérifier les origines de `https://app-IP.sslip.io/api/public/config` et le certificat de chaque domaine vidéo.
2. Lancer le mode enseignant et saisir le Riot ID d’un ami en partie. En mode test sans jeu, utiliser `--server https://app-IP.sslip.io` et créer la session depuis l’administration. Attendre « Diffusion en cours ». Comparer l’hôte et le chemin OBS à `readUrl` et `whepUrl` sans recopier la clé de publication.
3. Scanner le QR en 4G. Vérifier dans Safari la lecture intégrée muette, le bouton **Activer le son**, la carte et le son du jeu seul. Essayer aussi **Lecteur mobile** et le lien de secours. Arrêter avec **S** dans le lanceur ou avec **Arrêter** sur le site. Vérifier la fermeture du spectateur, le retour à l’accueil, l’arrêt OBS et l’état **Terminée**.
4. Avec deux workers mais un seul poste disponible, vérifier aussi le second relais. Sur le cluster de TP, hors diffusion, on peut temporairement limiter le Deployment MediaMTX à un réplica sur le second worker avec un `nodeSelector` sur `kubernetes.io/hostname`. Attendre l'expiration du cache et vérifier que seule son origine est proposée. Refaire le parcours, arrêter, puis retirer le sélecteur temporaire et rétablir les deux réplicas. Consigner le worker, l'origine, l'heure et le résultat.

### Essai à deux postes

1. Utiliser le mode normal, sans session active au départ. Sur deux postes réels A et B, ouvrir le [lanceur](INSTALLATION-PROF.md) pour le même site. Sur A, observer un ami en partie. Attendre **Diffusion en cours**, puis lancer une autre observation sur B en laissant A diffuser.
2. Vérifier que l’administration affiche deux diffusions et que chaque QR ouvre la bonne partie sur téléphone. Avec un seul relais, les chemins vidéo doivent être distincts. Avec deux relais prêts et visibles dans `relays` dès le départ, vérifier aussi que les origines diffèrent.
3. Appuyer sur **S** sur A. Vérifier que la session A passe à **Terminée** et que le jeu, OBS et la lecture sur B continuent. Arrêter ensuite B depuis l’administration et vérifier la fin de sa diffusion. Consigner les heures, les origines et le résultat pour chaque poste, sans clé ni lien de lecture.

## Supervision et débit des relais

### Page 29 · Installer la supervision et ouvrir Prometheus · 3 à 10 min par chart

Après le déploiement de la page 28, utiliser le kubeconfig du TP avec des droits sur les rôles de cluster et les définitions de ressources personnalisées (CRD). Éviter toute installation concurrente de l'opérateur pendant l'inventaire des [dix CRD du chart](https://github.com/prometheus-community/helm-charts/blob/kube-prometheus-stack-96.2.1/charts/kube-prometheus-stack/README.md#uninstall-helm-chart). Le script crée le namespace dédié `obs` avec le label `lol-watch-monitoring=true`. Un namespace préexistant sans ce label provoque un refus.

Choisir un **mot de passe réservé à la séance** (16 caractères minimum, [72 octets UTF-8 maximum pour bcrypt](https://pkg.go.dev/golang.org/x/crypto/bcrypt#GenerateFromPassword)). La saisie est masquée. Le script fournit le mot de passe à Caddy par l’entrée standard pour calculer le hachage bcrypt. Il transmet à kubectl les Secrets `obs/grafana-admin` et `lol/prometheus-auth` par l’entrée standard. Le second contient uniquement le hachage. Helm reçoit le numéro de version du premier pour renouveler le pod Grafana en cas de changement.

```powershell
.\scripts\install-monitoring.ps1
.\scripts\helm.ps1 list -n obs
.\scripts\kubectl.ps1 get pods,svc,pvc -n obs
.\scripts\kubectl.ps1 wait --for=condition=Ready pod -l app.kubernetes.io/name=prometheus -n obs --timeout=3m
```

**Accès web depuis un ordinateur ou un téléphone.** Reprendre les adresses affichées en fin de démarrage. Dans les exemples, remplacer `IP` par l’IPv4 du site `app-IP.sslip.io`, en gardant les points de l’adresse et le tiret après le nom du service. Le Caddy de ce seul worker sert les deux domaines définis dans `lol-config`.

| Adresse | Connexion | Service interne dans `obs` |
| --- | --- | --- |
| `https://prometheus-IP.sslip.io/targets` | Fenêtre d’authentification HTTP du navigateur, gérée par Caddy | `prometheus-operated:9090` |
| `https://grafana-IP.sslip.io` | Formulaire de connexion de Grafana | `mon-grafana:80` |

Utiliser **`admin` et le même mot de passe Grafana** pour les deux adresses. Ce compte donne des droits d’administration dans Grafana. Transmettre le mot de passe à l’enseignant en privé, séparément des liens. Garder le code invité et les jetons du site pour leurs usages respectifs.

Prometheus ne vérifie pas lui-même les identifiants. Caddy impose [`basic_auth`](https://caddyserver.com/docs/caddyfile/directives/basic_auth) sur le domaine public, retire l’en-tête `Authorization` avant transmission et limite la consultation à `GET`, `HEAD` et aux requêtes `POST` sur `/api/v1/query*`. Il bloque `/api/v1/admin` et ses sous-chemins. L’API d’administration est désactivée. Le rechargement par signal (`ProcessSignal`) évite que [l’opérateur active le rechargement HTTP](https://github.com/prometheus-operator/prometheus-operator/blob/v0.95.2/pkg/prometheus/promcfg.go#L1177-L1179).

**Changement d’adresse ou de mot de passe.** Si le worker du site change, relancer `configure-k8s.ps1` avec les options de la séance, puis `install-monitoring.ps1` pour actualiser les URL de Helm. Pour renouveler les deux accès, relancer l’installation avec le nouveau mot de passe. Un changement dans Grafana seul laisse l’ancien mot de passe sur Prometheus. Effectuer ces opérations hors diffusion. Le redémarrage de Caddy recharge le Secret et renouvelle les certificats éphémères. Sans le Secret, Caddy renvoie HTTP 503 sur les deux domaines. Un service indisponible derrière le proxy peut aussi donner HTTP 502. Le site et les relais gardent leurs propres routes.

[Helm 3.22.2](../scripts/helm.ps1) installe dans cet ordre les deux releases du [dépôt Prometheus Community](https://prometheus-community.github.io/helm-charts), avec `--wait --timeout 10m` chacune. L'adaptateur est installé dès cette étape. Il découvrira la série après le premier calcul de la règle, vérifié pages 34 à 36.

| Release | Chart et valeurs | Rôle |
| --- | --- | --- |
| `mon` | [kube-prometheus-stack 96.2.1](../k8s/monitoring/kps-values.yaml) | Opérateur, Prometheus, Grafana, kube-state-metrics et node-exporter. Alertmanager, règles et tableaux de bord génériques désactivés. |
| `adapt` | [prometheus-adapter 5.4.4](../k8s/monitoring/adapter-values.yaml) | Exposition de `lol_relay_bps` par pod via l'API des métriques personnalisées. |

**À valider.** Vérifier les deux releases et l’absence de PVC dans `obs`. Dans une fenêtre privée, ouvrir la page HTTPS **Targets**. Sans identifiants, vérifier la demande de connexion (HTTP 401). Après connexion, vérifier qu’au moins une cible Kubernetes est **UP**, notamment parmi kubelet et kube-state-metrics. Tester la requête PromQL `up` sur le téléphone. Si un service prêt reste inaccessible, vérifier les éventuelles NetworkPolicy de la séance en sortie de `lol` et en entrée de `obs`. Les seuls services publiés par Caddy dans `obs` sont ceux du tableau.

**Tunnel local facultatif.** Dans un autre terminal, lancer `.\scripts\prometheus.ps1` puis ouvrir [Targets en local](http://127.0.0.1:9090/targets). La redirection rejoint directement `svc/prometheus-operated` sur 9090, sans passer par l’authentification de Caddy. Les deux tunnels n’écoutent que sur `127.0.0.1` du poste. L’adresse `0.0.0.0` est interne au conteneur de redirection. Fermer avec Ctrl+C ou relancer si le pod est remplacé.

Le kubelet conserve cAdvisor pour le CPU du conteneur `api` de `lol`. kube-state-metrics suit les Deployments et les HPA de ce namespace. Le chart ignore les cibles inaccessibles du plan de contrôle managé (controller-manager, scheduler, etcd) et kube-proxy remplacé par Cilium. Sur 3 vCPU et 4 Go, surveiller les redémarrages et `.\scripts\kubectl.ps1 top pods -n obs` si Metrics Server est disponible. La rétention de **6 h** est une limite haute. Prometheus et Grafana utilisent un stockage éphémère, perdu au remplacement des pods.

### Pages 30 et 31 · Découvrir chaque relais · 1 à 2 min

Le lanceur kubectl ne monte aucun fichier de manifeste. Passer le YAML par l'entrée standard. Utiliser le même gestionnaire de champs que le script de configuration pour pouvoir réappliquer ces objets.

```powershell
.\scripts\kubectl.ps1 get crd podmonitors.monitoring.coreos.com prometheusrules.monitoring.coreos.com
Get-Content -Raw -Encoding UTF8 k8s\podmonitor.yaml | .\scripts\kubectl.ps1 apply --server-side --field-manager=lol-watch -n lol -f -
.\scripts\kubectl.ps1 get podmonitor mediamtx -n lol
.\scripts\kubectl.ps1 get pods -n lol -l app=mediamtx -o wide
```

**À valider.** Ouvrir **Targets** sur le domaine HTTPS de Prometheus ou par le tunnel local de la page 29. Vérifier que chaque relais apparaît **UP**. Comparer les noms des pods à la requête PromQL `up{namespace="lol",pod=~"mediamtx-.*"}`. Une valeur de 1 indique une collecte réussie. Une cible absente de la découverte ne produit aucune série.

Le [PodMonitor](../k8s/podmonitor.yaml) porte `release: mon` et sélectionne `app: mediamtx` dans `lol`. Prometheus lit `/metrics` toutes les 15 s sur le port nommé `metrics` (9998), sans `hostPort`, Service public ni règle de pare-feu. Seule l'action `metrics` est exclue de l'authentification HTTP. Les actions `publish` et `read` passent par `/api/media/auth` de l'API. Une collecte réussie ne valide pas la lecture WebRTC.

### Page 32 · Ouvrir Grafana et exporter le tableau de bord · 2 à 3 min

Ouvrir `https://grafana-IP.sslip.io` puis se connecter avec `admin` et le mot de passe de la page 29. Dans **Tableaux de bord**, ouvrir **LoL Watch — API et relais**. Grafana utilise cette adresse HTTPS comme URL racine. L’inscription, l’accès anonyme et l’intégration dans une iframe sont désactivés.

```powershell
.\scripts\kubectl.ps1 get configmap -n obs -l grafana_dashboard=1
```

**Tunnel local facultatif.** Lancer `.\scripts\grafana.ps1` dans un terminal dédié et ouvrir [le tableau sur localhost](http://localhost:3000/d/lol-watch/lol-watch-api-et-relais). Le port 3000 du poste rejoint le port 80 de `svc/mon-grafana`. Si le navigateur refuse le cookie de session `Secure` sur HTTP local ou revient à l’écran de connexion, utiliser l’adresse HTTPS. Conserver les réglages `Secure` et `SameSite=Strict`.

Les Services de consultation restent internes, sans Ingress. Le sidecar Grafana charge le [JSON versionné](../k8s/monitoring/dashboard-lol-watch.json) depuis la ConfigMap `dashboard-lol-watch` marquée `grafana_dashboard=1`. La source Prometheus a pour UID `prometheus`.

**À valider.** Six panneaux Time series, dix dernières minutes, actualisation toutes les 15 s. Attendre plusieurs collectes. Les panneaux HPA et débit enregistré se remplissent aux étapes suivantes. Depuis le menu de partage du tableau, exporter le JSON en gardant la source locale. Conserver aussi des captures datées, car le JSON ne contient pas les mesures.

| Panneau | Lecture attendue |
| --- | --- |
| CPU API par pod | `1000 * sum by (pod) (rate(container_cpu_usage_seconds_total{namespace="lol",container="api"}[2m]))`, ligne à 60 mCPU. |
| Débit sortant par relais | `8 * sum by (pod) (rate(paths_outbound_bytes{namespace="lol"}[1m]))` en bit/s, ligne à 4 000 000. |
| Pods API disponibles | `kube_deployment_status_replicas_available{namespace="lol",deployment="api"}` en nombre de pods disponibles. |
| Demande des HPA | `kube_horizontalpodautoscaler_status_desired_replicas{namespace="lol"}` par HPA. |
| Débit enregistré | `lol_relay_bps{namespace="lol"}` par pod, y compris les relais au repos. |
| Collecte | `up` par cible, 0 en échec et 1 en succès. |

### Essai CPU facultatif des pages 26 et 27

Garder Grafana ouvert dans le navigateur et, si le tunnel local est utilisé, laisser la redirection active. Le HPA reçoit le CPU de **Metrics Server**. Prometheus sert à comparer les mesures et les réplicas pendant le test.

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

# 3. Autre terminal, observations datées toutes les 15 s (aussi dans .tools\hpa-observations.log)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\watch-hpa.ps1 -Minutes 12

# 4. Terminal 1, Grafana ouvert, charge k6 (1 min à 5, 3 min à 20 utilisateurs, puis arrêt)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\k6.ps1 -Url https://app-IP.sslip.io/api/public/load

# 5. Après observation du retour à 1 pod, désactiver la route de charge (le HPA reste)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\configure-k8s.ps1 -DatabaseHost DB_HOST -Image $image -WithAutoscaling
```

Relever le CPU et le nombre de pods **avant** k6, pendant la charge et après l'arrêt. Le démarrage de .NET peut déjà porter le HPA à 6 pods, comme le montrent les [relevés du 14 décembre](#relevés-du-hpa-le-14-décembre). Prolonger le suivi au-delà de 12 min si nécessaire. Noter l'heure de fin de k6 et celle du retour à 1 pod (délai demandé page 27). La fenêtre de stabilisation est de 5 min.

Dans Grafana, comparer les réplicas demandés et disponibles. La ligne à 60 mCPU correspond à 60 % des 100 mCPU demandés par pod. Le HPA raisonne sur une moyenne entre pods. Les courbes CPU par pod sont lissées sur deux minutes et peuvent différer de `kubectl get hpa`. Reconfigurer l'application relance ses pods, d'où l'intérêt de terminer les observations avant l'étape 5.

Choix :

- Route `/api/public/load` : calcul local borné (100 000 SHA-256, environ 35 ms de CPU), sans appel à Riot, sans paramètre ni stockage. Elle échappe à la limite de 120 requêtes/min (k6 part d'une seule adresse) et n'existe que si `LOAD_TEST_ROUTE=true`.
- Le Deployment `api` ne fixe plus `replicas` : le HPA le pilote sans être réécrit à chaque déploiement (page 26).
- k6 1.4.2 dans Docker (`grafana/k6`), comme Terraform et kubectl.
- Sessions dans PostgreSQL : les pods ajoutés par le HPA servent les mêmes sessions.

Vérifié le 4 décembre 2026 : test web (route absente par défaut, présente et non limitée avec `LOAD_TEST_ROUTE`), mesure de la route (35 ms sur 1 CPU), essai k6 de 10 s contre une instance locale (277 requêtes, 100 % de réussite, CPU saturé), manifestes valides.

### Pages 33 et 34 · Enregistrer le débit · 1 à 2 min

```powershell
Get-Content -Raw -Encoding UTF8 k8s\debit.yaml | .\scripts\kubectl.ps1 apply --server-side --field-manager=lol-watch -n lol -f -
.\scripts\kubectl.ps1 get prometheusrule debit -n lol
```

**À valider.** Dans [Rules](http://127.0.0.1:9090/rules), le groupe `lol.relais` est sain. Interroger `lol_relay_bps{namespace="lol"}`. Chaque relais collecté doit avoir une valeur, normalement zéro au repos. L'opérateur sélectionne les deux objets de `lol` par le label par défaut `release: mon`.

Le [code de MediaMTX 1.21.3](https://github.com/bluenviron/mediamtx/blob/v1.21.3/internal/metrics/metrics.go#L297-L326) expose bien `paths_outbound_bytes` comme dans le support. La [règle](../k8s/debit.yaml) calcule la variation par seconde sur une minute, additionne les chemins par namespace et pod, puis multiplie par huit. Si le taux manque, la branche `or` fournit zéro uniquement pour une cible `up == 1`. Une cible en panne doit être diagnostiquée dans Targets.

### Pages 35 et 36 · Vérifier Prometheus Adapter · 1 à 3 min

```powershell
.\scripts\kubectl.ps1 get apiservice v1beta1.custom.metrics.k8s.io
.\scripts\custom-metrics.ps1
# Requete brute equivalente apres disponibilite de l'APIService
.\scripts\kubectl.ps1 get --raw "/apis/custom.metrics.k8s.io/v1beta1/namespaces/lol/pods/*/lol_relay_bps"
```

**À valider.** `Available=True` et une entrée par pod MediaMTX dans `items`, avec le nom du pod et la valeur en bit/s. Une liste vide ou une erreur empêche de valider la mesure. Attendre le prochain cycle de découverte (1 min) puis vérifier Prometheus et les journaux de `adapt`. La release interroge `http://prometheus-operated.obs.svc:9090`. La seule règle personnalisée relie les labels `namespace` et `pod` aux ressources Kubernetes et prend le maximum par groupe. Le HPA CPU continue à utiliser Metrics Server.

### Page 37 · Activer le HPA vidéo et provoquer une demande · 4 à 8 min

Vérifier qu'un seul worker est prêt avant la démonstration. Après un essai k6, attendre le retour à un worker si le pool a grandi. Terminer toute session avant la reconfiguration.

```powershell
.\scripts\kubectl.ps1 get nodes -o wide
.\scripts\configure-k8s.ps1 -DatabaseHost DB_HOST -Image $image -WithAutoscaling -WithVideoAutoscaling -TestStreamOnly
.\scripts\kubectl.ps1 rollout status deployment/api -n lol --timeout=3m
.\scripts\kubectl.ps1 rollout status deployment/mediamtx -n lol --timeout=3m
.\scripts\kubectl.ps1 rollout status daemonset/caddy -n lol --timeout=3m
.\scripts\custom-metrics.ps1
.\scripts\kubectl.ps1 get hpa -n lol
```

`-WithVideoAutoscaling` vérifie les CRD, réapplique le PodMonitor et la règle puis active le [HPA vidéo](../k8s/hpa-video.yaml). Le Deployment ne déclare aucun nombre de réplicas. Le HPA vise `4M` (4 000 000 bit/s **en moyenne par pod**), de 1 à 3 réplicas. La réduction automatique est désactivée pour éviter de retirer un relais en cours de diffusion. Conserver cette option à chaque reconfiguration qui doit laisser le HPA actif. `-WithAutoscaling` active indépendamment le HPA CPU.

Dans un terminal dédié, démarrer la chronologie **avant** les lecteurs. Laisser tourner jusqu'à la confirmation des deux relais, puis arrêter avec Ctrl+C. Le fichier reste dans `.tools` hors Git.

```powershell
$journal = ".tools\relais-$(Get-Date -Format yyyyMMdd-HHmmss).log"
while ($true) {
    & {
        Get-Date -Format o
        .\scripts\kubectl.ps1 get hpa -n lol
        .\scripts\kubectl.ps1 get pods -l app=mediamtx -n lol -o wide
        .\scripts\kubectl.ps1 get nodes -o wide
    } | Tee-Object -FilePath $journal -Append
    Start-Sleep -Seconds 10
}
```

Dans un autre terminal, connecter l'agent au site du worker initial.

```powershell
.\agent.cmd --server https://app-IP.sslip.io
```

1. Le mode `TEST_STREAM_ONLY=true` permet de diffuser sans lancer LoL. Suivre la [préparation de la fenêtre OBS](TEST-DIFFUSION.md#choisir-la-fenêtre-capturée) avec `https://app-IP.sslip.io/test-source.html`. Capturer uniquement cette fenêtre dans la scène et le profil **LoL Watch**. Garder la fenêtre visible.
2. Sur le site, choisir **Tester la diffusion** et attendre **Diffusion en cours**. Ouvrir le QR ou le lien de la **même session** sur plusieurs téléphones ou onglets. Démarrer effectivement la lecture dans chacun. Noter l'heure et l'origine du relais initial, sans clé.
3. Une lecture 720p représente environ 2 à 4 Mbit/s. Prévoir deux ou trois lecteurs et laisser se remplir la fenêtre d'une minute. Ajuster progressivement pour viser **5 à 7 Mbit/s au total**. Un débit proche de 4 Mbit/s peut rester dans la tolérance du HPA. Au-delà de 8 Mbit/s, il peut demander directement trois relais.
4. Si le débit reste insuffisant, baisser temporairement `averageValue` d'après la mesure, par exemple `2M` pour environ 3 Mbit/s. Réappliquer uniquement le HPA avec la commande ci-dessous. Consigner ce seuil, puis restaurer `4M` et réappliquer le fichier. Le seuil Grafana reste celui du support.

```powershell
# Seulement pour changer ou restaurer le seuil sans redemarrer les relais
Get-Content -Raw -Encoding UTF8 k8s\hpa-video.yaml | .\scripts\kubectl.ps1 apply --server-side --field-manager=lol-watch -n lol -f -
.\scripts\kubectl.ps1 describe hpa mediamtx -n lol
.\scripts\kubectl.ps1 get events -n lol --field-selector=reason=FailedScheduling
```

**À valider.** Le HPA demande un deuxième relais. Avec un seul worker, ce pod reste `Pending` en raison de l'anti-affinité obligatoire par `kubernetes.io/hostname` et des ports hôte occupés. Le pool est déjà en autoscaling, cette attente peut donc être brève. Conserver les événements de placement et les heures réelles. Si le pool comportait déjà deux workers, ne pas conclure que l'attente a été démontrée.

### Pages 38 et 39 · Observer le nouveau worker et les sessions · 3 à 10 min

```powershell
.\scripts\kubectl.ps1 get nodes -o wide
.\scripts\kubectl.ps1 get pods -n lol -o wide
.\scripts\kubectl.ps1 get events -n lol '--sort-by=.metadata.creationTimestamp'
.\scripts\kubectl.ps1 get hpa mediamtx -n lol
.\scripts\custom-metrics.ps1
Invoke-RestMethod https://app-IP.sslip.io/api/public/config
```

**À valider.** Deux relais `Ready` sur deux workers distincts, chacun avec Caddy et une IPv4 publique. Contrôler les deux cibles **UP**, les deux valeurs de débit et, après le cache de 15 s, les deux origines dans `relays`. Le second relais peut rester à zéro. Vérifier la continuité de la lecture initiale et l'origine inchangée de `readUrl`, `whepUrl` et du QR.

Garder la première diffusion active. Préparer la fenêtre OBS sur un deuxième poste, y connecter l’agent avec `--server` au même site et choisir de nouveau **Tester la diffusion** dans l’administration. Seul le deuxième agent doit démarrer cette mission, sur le relais libre. Ouvrir le nouveau QR, vérifier la lecture sur les deux relais, puis arrêter la première session sans interrompre la seconde.

Le [pool Terraform](../infra-kapsule/main.tf) démarre à 1 et autorise 1 à 3 workers. `ignore_changes = [size]` évite que Terraform ramène le pool à sa taille initiale. La [sortie pool_nodes](../infra-kapsule/outputs.tf) parcourt tous les nœuds du dernier état Terraform enregistré. Utiliser `get nodes` pour le suivi en direct. Les règles ciblent `scaleway_k8s_pool.workers.security_group_id`. Les nouveaux workers du même pool partagent donc le groupe de sécurité, avec TCP 80, 443, 8189 et 30080, UDP 8189 et aucune ouverture de 9998. Comparer les groupes des deux instances dans la console et contrôler les certificats vidéo et la lecture sur le second worker en séance.

Après le test, choisir **Arrêter** pour la seconde session et fermer les deux agents. Sur le poste du TP, la compilation du 14 décembre inclut l'effacement du jeton OBS après l'arrêt. Si le cluster est conservé pour un autre exercice, repasser à la configuration normale hors diffusion. L'absence de `-TestStreamOnly` force `TEST_STREAM_ONLY=false` et rétablit la saisie de la clé Riot.

```powershell
# Uniquement si l'application doit continuer a fonctionner en mode normal
.\scripts\configure-k8s.ps1 -DatabaseHost DB_HOST -Image $image -WithAutoscaling -WithVideoAutoscaling
```

### Page 40 · Conserver les preuves · 3 à 5 min

```powershell
.\scripts\terraform-scaleway.ps1 -Module kapsule plan
.\scripts\kubectl.ps1 get hpa -n lol
.\scripts\kubectl.ps1 get pods -n lol -o wide
.\scripts\kubectl.ps1 get nodes -o wide
```

**À valider.** Relire le second plan. Aucune modification de ressource attendue, les IP de `pool_nodes` peuvent changer dans les sorties. Conserver le JSON exporté, les captures de Targets et Grafana couvrant la montée en charge, les résultats de l'API personnalisée et le journal horodaté. Y reporter le nombre de lecteurs, le débit et le seuil, les heures de demande, de mise en attente et de disponibilité, les deux associations pod/worker et la continuité de la session. Si l'essai dépasse dix minutes, élargir la plage avant la capture. Masquer jetons, liens privés et identifiants. Garder plans, état Terraform, kubeconfig et sauvegardes hors des preuves partagées.

### Page 40 · Retirer les composants puis détruire l'infrastructure · 5 à 15 min

Arrêter les diffusions, les relevés et les éventuelles redirections. Vérifier le contexte et les noms avant de supprimer les ressources du seul cluster de TP. Le retrait de la supervision supprime aussi le Secret `lol/prometheus-auth`.

```powershell
.\scripts\kubectl.ps1 config current-context
.\scripts\kubectl.ps1 delete hpa mediamtx api -n lol --ignore-not-found
.\scripts\install-monitoring.ps1 -Uninstall
.\scripts\kubectl.ps1 delete namespace lol --ignore-not-found --timeout=5m
.\scripts\kubectl.ps1 delete clusterrolebinding lol-node-reader --ignore-not-found
.\scripts\kubectl.ps1 delete clusterrole lol-node-reader --ignore-not-found
.\scripts\kubectl.ps1 get namespace obs lol --ignore-not-found
.\scripts\kubectl.ps1 get crd -l lol-watch-monitoring=true
```

**À valider.** Plus de HPA, de releases `adapt` et `mon`, de namespaces `obs` et `lol`, ni de CRD du TP. Le script appelle `helm uninstall adapt mon -n obs`. [Helm conserve les CRD](https://helm.sh/docs/chart_best_practices/custom_resource_definitions/). Le script repère à l'installation les nouvelles définitions de `monitoring.coreos.com`, retire les deux objets du TP puis vérifie que les types marqués ne contiennent plus d'objets dans les autres namespaces. Si cette vérification échoue, contrôler les objets restants avant de relancer. Le retrait de `obs` efface aussi le Secret et le tableau de bord. Le script supprime les volumes locaux `lol-watch-helm-cache` et `lol-watch-helm-config`.

```powershell
.\scripts\terraform-scaleway.ps1 -Module kapsule plan -destroy -out=suppression-p40.tfplan
.\scripts\terraform-scaleway.ps1 -Module kapsule show suppression-p40.tfplan
# Apres relecture des six ressources de l'equipe uniquement
.\scripts\terraform-scaleway.ps1 -Module kapsule apply suppression-p40.tfplan
.\scripts\terraform-scaleway.ps1 -Module kapsule state list
docker logout rg.fr-par.scw.cloud
```

**À valider.** Six ressources détruites, commande `state list` réussie sans aucune ligne. Effacer ensuite le kubeconfig et les plans de cette séance, puis traiter les sauvegardes d'état comme des secrets.

## Contrôles hors cluster du 14 décembre

Les contrôles ont tous réussi lors de la reprise avec Docker le 14 décembre 2026. kubeconform a ignoré une ressource du rendu Helm faute de schéma.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test-kapsule-offline.ps1 -Check All
```

| Contrôle | Résultat |
| --- | --- |
| Helm · `mon` (kube-prometheus-stack 96.2.1) | 46 objets, 0 PVC. |
| Helm · `adapt` (prometheus-adapter 5.4.4) | 11 objets, 0 PVC. |
| kubeconform · rendu Helm | 57 ressources, 56 valides, 0 invalide, 1 ignorée (schéma absent). |
| kubeconform · `k8s/*.yaml` | 17 ressources, 17 valides, y compris le PodMonitor, la PrometheusRule et les HPA. |
| MediaMTX 1.21.3 en local | `/metrics` expose `paths_inbound_bytes`, `paths_outbound_bytes`, `paths_bytes_received` et `paths_bytes_sent`. Le nom `paths_outbound_bytes` indiqué dans le support est correct. |
| Terraform 1.17.1 | `terraform validate` réussi. 6 tests simulés sur 6 réussis. Le nouveau test du pool échoue sur l'ancien `main.tf`. |

Le [script de contrôle](../scripts/test-kapsule-offline.ps1) exécute un conteneur à la fois avec deux CPU, sans kubeconfig ni état. Il nécessite le cache Linux du fournisseur Scaleway 2.89.0 déjà initialisé dans `infra-kapsule/.terraform/providers`. Les charts, schémas publics et images peuvent nécessiter un téléchargement. Pour isoler un contrôle, utiliser `-Check Helm`, `-Check Manifests`, `-Check MediaMTX` ou `-Check Terraform`.

## Vérifié hors ligne (4 décembre 2026)

- 130 tests .NET (avec le test de la route de charge), dont 6 sur un vrai PostgreSQL 17 (4 « pods » en parallèle : mission livrée une seule fois ; clé effacée après remise ; ordre d'arrêt livré une fois ; redémarrage sans perte).
- Deux conteneurs web sur la même base : session créée sur l'un, réclamée sur l'autre, réclamation suivante vide, état et autorisation de lecture partagés, survie au redémarrage.
- Terraform : `fmt`, `validate`, 6 tests (cluster, worker, PostgreSQL privé, registre privé, ports du worker, refus d'un mot de passe faible). Transport du mot de passe vérifié avec de fausses valeurs (plan et apply).
- Manifestes : kubeconform, 8 ressources valides.

## Constaté en séance le 4 décembre 2026

- `PostgreSQL-16` accepté ; `hostPort` fonctionne avec cilium sur Kapsule.
- Le groupe de sécurité Kapsule refuse tout en entrée : les ports sont ouverts par `scaleway_instance_security_group_rules.workers`.
- Le kubeconfig administrateur est aussi dans le state Terraform local : il peut en être extrait vers `.tools\kubeconfig-lol.yaml` sans passer par la console.
- Le plan de suppression compte **6** ressources (avec les règles du pare-feu).
