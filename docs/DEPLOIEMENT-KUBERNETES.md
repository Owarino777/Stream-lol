# Kubernetes sur Scaleway Kapsule

[Retour au README](../README.md) · [Déployer sur Scaleway](DEPLOYER-SUR-SCALEWAY.md) · [État du projet](AVANCEMENT.md)

Vérifiez les [prérequis](REPRENDRE-LE-PROJET.md), puis suivez le guide de déploiement pour [Windows](DEPLOYER-SUR-SCALEWAY.md) ou [macOS et Linux](DEPLOYER-DEPUIS-MAC-LINUX.md).
Vous trouverez ici le fonctionnement du cluster, les contrôles après démarrage et la procédure d’installation manuelle sur un cluster dédié. Les durées sont indicatives.

- Comprendre la [persistance des sessions](#postgresql-et-sessions-partagées) et le [choix du relais](#un-relais-par-worker).
- [Déployer manuellement](#procédure), puis vérifier [OBS et le téléphone](#validation-obs-et-téléphone) ou [deux postes](#essai-à-deux-postes).
- [Ouvrir la supervision](#supervision-et-débit-des-relais) et suivre la montée en charge de [l’API](#essai-facultatif-de-charge-de-lapi) ou des [relais vidéo](#provoquer-la-demande-dun-deuxième-relais).
- [Mettre à jour le déploiement](#mettre-à-jour-le-déploiement), [supprimer les ressources créées manuellement](#nettoyage-manuel) ou [simuler les commandes hors ligne](#contrôles-hors-cluster).

## Lire le déploiement

Un **cluster** réunit les machines sur lesquelles Kubernetes exécute les applications. Chaque **worker** est un nœud de calcul du groupe appelé **pool**.
Un **pod** héberge un ou plusieurs conteneurs. Une **réplique** est une copie de ce pod.
Un `Deployment` maintient le nombre de répliques demandé. Un `DaemonSet` place un pod sur chaque nœud éligible.
Un **Service** fournit une adresse stable pour joindre les pods.

Un **HPA** (Horizontal Pod Autoscaler) ajuste le nombre de pods selon une mesure. Kapsule peut ajouter des nœuds si des pods ne trouvent pas de place.
Un **espace de noms** (namespace) regroupe les objets d’une même application. Le projet utilise `lol` pour la diffusion et `obs` pour la supervision.
Une `ConfigMap` contient des paramètres ordinaires. Un `Secret` contient des données confidentielles.
Pour les termes propres au projet, consultez le [lexique de l’architecture](ARCHITECTURE.md).

| Fichiers | Fonction |
| --- | --- |
| [Terraform](../infra-kapsule/main.tf) | Réseau privé `pn-EQUIPE`, cluster `lol-EQUIPE` avec Cilium, pool `workers-EQUIPE` de 1 à 3 DEV1-M avec IPv4 publique, PostgreSQL privé `lol-db-EQUIPE` sur DB-DEV-S, registre privé `lol-EQUIPE` et règles de pare-feu. |
| [kubectl](../scripts/kubectl.ps1) | Client Kubernetes 1.37.0 dans Docker. Le fichier d’accès au cluster (kubeconfig) est monté en lecture seule. |
| [Configuration](../scripts/configure-k8s.ps1) | Sélection de l’adresse du site, configuration des accès et application des manifestes. Les secrets passent par l’entrée standard de kubectl. |
| [API](../k8s/api.yaml) | Application sur 8080, sondes `/health`, demande de 100 millièmes de processeur (100 mCPU) et 128 Mio de mémoire. Service interne sur 80, accessible sur chaque nœud via le port 30080 (NodePort). |
| [MediaMTX](../k8s/mediamtx.yaml) | Au plus un relais par nœud. Ports hôte 8889 en TCP et 8189 en UDP et TCP. Mesures sur le port interne 9998. |
| [Caddy](../k8s/caddy.yaml) et [permissions](../k8s/rbac.yaml) | HTTPS sur chaque nœud. Comptes de service distincts `caddy`, `relay` et `api`. |
| [HPA de l’API](../k8s/hpa-api.yaml) et [charge k6](../k6/charge.js) | Entre un et six pods. Cible moyenne de 60 % de la demande de processeur. |
| [Installation](../scripts/install-monitoring.ps1) et [valeurs Helm](../k8s/monitoring/) | Prometheus collecte les mesures, Grafana les affiche, Prometheus Adapter les fournit à Kubernetes. |
| [PodMonitor](../k8s/podmonitor.yaml) et [PrometheusRule](../k8s/debit.yaml) | Collecte sur chaque relais et calcul du débit sortant en bit/s par pod. |
| [HPA vidéo](../k8s/hpa-video.yaml) | Entre un et trois relais, cible moyenne de 4 Mbit/s par pod. Réduction automatique désactivée. |

### Accès public et stockage

- **Accès public.** L’agent exige HTTPS pour les adresses publiques. Caddy utilise les ports 80 et 443 pour les certificats et l’accès sécurisé. Le port 8889 du relais reste derrière le pare-feu. Réservez le port 30080 au contrôle de `/health` sans identifiants. N’y envoyez jamais de jeton.
- **Disques locaux.** Le module utilise `l_ssd` pour les nœuds et `lssd` pour PostgreSQL. Il ne nécessite aucun disque Block Storage. La base n’est pas répliquée en haute disponibilité et ses sauvegardes sont désactivées. Sa destruction efface les sessions.

## PostgreSQL et sessions partagées

[Le serveur](../src/LoLWatch.Web/Program.cs) sélectionne [PostgreSQL](../src/LoLWatch.Web/Sessions/PostgresSessionBackend.cs) si `DATABASE_URL` est renseignée.
Sans cette valeur, il utilise le [fichier JSON](../src/LoLWatch.Web/Sessions/FileSessionBackend.cs) prévu pour une seule instance, par exemple sur la VM.

- **Accès.** La base est sur le réseau privé. Terraform reçoit le mot de passe dans une variable éphémère et l’envoie via `password_wo`. Il ne le conserve ni dans le plan ni dans l’état. Le mode manuel le redemande à l’application du plan. Le démarrage automatique réutilise la saisie en mémoire. La chaîne de connexion figure dans le Secret `lol-secrets` de Kubernetes.
- **Création.** Au premier accès au stockage, le serveur initialise `lol_sessions`. Il ajoute au besoin les colonnes `agent_id`, `targeted` et `camera` sans supprimer les sessions. Il crée aussi `lol_agents` pour la présence des postes.
- **Remise unique.** Les modifications des sessions passent par une transaction et un verrou partagé entre les pods. Deux pods ne peuvent pas remettre la même mission en parallèle. L’API retire la clé spectateur de la session en attente à la remise de la mission. L’agent lit aussi la clé de l’ami dans le client LoL local.
- **Reprise.** Un remplacement de pod API conserve les sessions. Le navigateur et l’agent peuvent attendre si aucun autre pod n’est prêt. Le succès de `/health` confirme que le serveur répond. Pour tester la base, ouvrez aussi la liste des sessions.
- **Présence.** Les signaux de présence sont enregistrés séparément du verrou des missions. Une présence expire au plus tard après 30 s sans renouvellement. L’expiration ne libère pas une réservation.

[Les règles d’attribution](../src/LoLWatch.Web/Sessions/SessionStore.cs) sont communes aux deux stockages.

1. Un lanceur réserve son poste dès la création. L’administration peut choisir un poste connecté libre, ou **Premier poste libre**. Dans ce dernier cas, l’agent libre qui réclame une mission reçoit la plus ancienne demande sans titulaire. Un poste choisi qui disparaît garde sa réservation.
2. Une seule observation active est permise par agent. Les états `Queued`, `Starting`, `Streaming` et `Stopping` occupent chacun une place. Le plafond commun est de six par défaut. L’option `-MaxSessions` accepte de 1 à 50 et renseigne `MAX_ACTIVE_SESSIONS` dans `lol-config`.
3. Le serveur vérifie la capacité sous verrou avant la recherche Riot, puis à l’écriture. Une demande identique avec le même `requestId` retrouve sa session. Une nouvelle demande au-delà du plafond reçoit le statut `409`, même en mode test.
4. Le plafond laisse toujours arrêter une session active. Reprendre l’arrêt d’un ancien échec attribué à un agent nécessite une place libre et un agent sans autre observation active. En cas de refus, vérifiez immédiatement OBS et le jeu sur le poste concerné.

## Un relais par worker

Il s’agit d’un **maximum**. Un worker peut héberger Caddy sans relais. Le nombre de relais et le nombre de workers évoluent séparément.
La [VM](DEPLOIEMENT-SCALEWAY.md) et Compose gardent un relais fixe défini par `MEDIAMTX_PUBLIC_URL`.

### Du worker au téléphone

1. À la configuration initiale, le script recense les workers autorisés à recevoir de nouveaux pods, hors plan de contrôle. Il prend l’IPv4 publique du plus ancien, départagé par son nom, pour `APP_DOMAIN`. Chaque worker doit avoir une IPv4 publique.
2. Sur chaque pod MediaMTX ou Caddy, Kubernetes fournit le nom du nœud (`spec.nodeName`). Un conteneur d’initialisation lit la première IPv4 `ExternalIP` de ce nœud. Il écrit la configuration dans un volume temporaire `emptyDir`. Sans adresse, il échoue. MediaMTX annonce cette IP dans `webrtcAdditionalHosts`.
3. L’origine vidéo est construite avec `RELAY_URL_TEMPLATE=https://video-{ip}.sslip.io`. Caddy transmet les échanges de connexion au Service `mediamtx`. La politique `internalTrafficPolicy: Local` impose le relais du même worker. Les données audio et vidéo WebRTC passent directement par 8189, en UDP ou TCP.
4. Seul le Caddy du nœud choisi pour le site sert aussi `APP_DOMAIN`, Grafana et Prometheus. Il transmet les demandes du site au Service `api`.
5. Avec `RELAY_DISCOVERY=kubernetes`, l’[annuaire de l’API](../src/LoLWatch.Web/Relays/) consulte le service interne `kubernetes.default.svc` en HTTPS. Il utilise le certificat, l’espace de noms et le jeton du compte de service. Il retient les pods `app=mediamtx` en phase `Running` avec `Ready=True`. Il lit leurs nœuds pour retrouver les origines vidéo.
6. Chaque pod API garde cette liste au plus 15 s. Le rafraîchissement relit le jeton et dispose de 3 s. L’attente d’un rafraîchissement concurrent est aussi limitée à 3 s.
7. À chaque nouvelle session, y compris en test, l’API compte les sessions actives par relais. Elle choisit le relais prêt le moins chargé, puis la première adresse par ordre alphabétique en cas d’égalité. Deux demandes simultanées peuvent lire le même décompte. Pour éprouver la répartition, créez la seconde après la première.

### Adresses de lecture et de publication

La colonne `relay_base_url` fixe l’origine `R` pour toute la session. Le chemin `P` est formé de `session-` et de 32 chiffres hexadécimaux. La mission OBS reçoit `R/P/whip` pour la publication.
La réponse de `GET /api/public/sessions/{id}` contient les champs suivants.

| Champ | Valeur | Utilisation |
| --- | --- | --- |
| `readUrl` | `R/P` | Destination du QR sur Kapsule. Caddy sert le lecteur LoL Watch depuis l’API. |
| `whepUrl` | `R/P/whep` | Négociation de la lecture WebRTC avec MediaMTX. |
| `qrUrl` | `/api/public/sessions/{id}/qr.svg` | Image du QR. |

L’adresse `R/P/` avec la barre finale ouvre le lecteur natif MediaMTX en secours.
Sur le domaine vidéo, Caddy transmet aussi à l’API l’état de la session et les commandes de caméra.
Le site propose un second accès par `/player.html?session=…`.
La politique de sécurité du navigateur (CSP) autorise les origines découvertes, visibles dans `relays` de `/api/public/config`.
Le champ historique `relay` contient la première origine ou `null`. MediaMTX accepte les deux origines HTTPS du relais et du site via `webrtcAllowOrigins`.

**Gardez les liens de lecture et les QR privés.** Toute personne qui les obtient peut voir la partie et demander un changement de cadrage lorsque les commandes sont disponibles.

### Certificats HTTPS

Le [répertoire de données de Caddy](https://caddyserver.com/docs/conventions#data-directory) contient les certificats, les clés privées et les comptes ACME utilisés pour les obtenir. Le cluster conserve ces fichiers dans le Secret `lol/caddy-storage`. Un répertoire `hostPath` dépendrait du disque du nœud, que le pool peut remplacer. Le Secret reste disponible sur un nouveau nœud qui reprend **la même IPv4**. Il ne nécessite aucun disque Block Storage.

1. Le déploiement crée le Secret sans déclarer son champ `data`. Les applications suivantes préservent les entrées. Le [script de construction des manifestes](../scripts/k8s-components.ps1) insère le [programme de stockage](../k8s/caddy-storage.py) dans la ConfigMap et le prend en compte dans l’empreinte du pod.
2. Le [conteneur annexe natif](https://kubernetes.io/docs/concepts/workloads/pods/sidecar-containers/) lit l’IPv4 du nœud et restaure son entrée dans `/data/caddy`, un volume de travail en mémoire. La sonde de démarrage attend la fin de la restauration et la préparation du Caddyfile. Une adresse encore inconnue commence à vide. Une lecture refusée ou une sauvegarde invalide bloque le démarrage.
3. Toutes les trois secondes et à l’arrêt normal, le conteneur vérifie les changements. Il écarte les verrous, vérifie les paires TLS et relit les fichiers avant l’envoi. Un `PATCH` HTTPS limité à l’entrée de cette IPv4 préserve les autres workers. Le pod devient prêt après la restauration ou la sauvegarde d’au moins un certificat. Le contrôle HTTPS du site reste indispensable. Les arguments, le manifeste de déploiement et les journaux du programme ne contiennent aucune clé.
4. Après confirmation de la suppression du déploiement, le script tente de retirer le Secret si le cluster répond. La suppression du namespace `lol` ou du cluster efface également la sauvegarde. Un autre cluster doit obtenir ses propres certificats. Le premier remplacement d’un ancien pod sans sauvegarde peut encore nécessiter une émission.

**Contrôle sur le terrain.** À la première émission, vérifiez le message `Stockage Caddy sauvegardé.` dans les journaux de `caddy-storage`. Si le déploiement reste en attente, vérifiez les erreurs d’émission dans `caddy` et de sauvegarde dans `caddy-storage`. Hors renouvellement et hors diffusion, comparez le numéro de série du certificat public avant et après le remplacement du pod sur la même IP, puis testez `/health` et la vidéo. Ne demandez jamais les données du Secret. Une panne brutale avant la première écriture ou un échec persistant du `PATCH` peut perdre les dernières modifications. Surveillez aussi la [limite de 1 Mio par Secret](https://kubernetes.io/docs/concepts/configuration/secret/#size-limit) pour l’ensemble des adresses. L’encodage base64 est réversible. Limitez les accès administratifs et vérifiez le chiffrement au repos du cluster.

**En cas de refus d’émission pour le site**, respectez le délai indiqué par [Let’s Encrypt](https://letsencrypt.org/docs/rate-limits/#new-certificates-per-exact-set-of-identifiers) ou [choisissez un autre nom](REPRENDRE-LE-PROJET.md#changer-le-nom-du-site). Les autres quotas restent applicables.

### Permissions et incidents

| Compte dans `lol` | Droits accordés par les [rôles Kubernetes](../k8s/rbac.yaml) |
| --- | --- |
| `relay` | Le rôle de cluster `lol-node-reader` autorise la lecture (`get`) d’un nœud nommé. Seul le conteneur d’initialisation de MediaMTX reçoit le jeton du compte. |
| `caddy` | Même lecture des nœuds. Le rôle `caddy-storage` autorise uniquement `get` et `patch` sur le Secret nommé `caddy-storage` de `lol`. Seul le conteneur annexe reçoit le jeton. |
| `api` | Même droit sur les nœuds. Le rôle `pod-reader` ajoute la lecture et la liste (`get` et `list`) des pods dans `lol`. |

Le compte de déploiement doit pouvoir créer ces rôles et leurs liaisons. Ces rôles ne permettent de lister ni les nœuds ni les Secrets. Les comptes `relay` et `api` ne peuvent lire aucun Secret via l’API Kubernetes. Le [contrôle d’accès par nom](https://kubernetes.io/docs/reference/access-authn-authz/rbac/#referring-to-resources) porte sur le Secret entier. Les conteneurs de stockage partagent cette permission entre workers.

- **Aucun relais prêt.** La création renvoie le statut `409` sans réserver le poste. Si la découverte échoue, la configuration publique renvoie une liste vide. Vérifiez les permissions et la couverture du [nom interne de l’API Kubernetes](https://kubernetes.io/docs/tasks/run-application/access-api-from-pod/#directly-accessing-the-rest-api) par son certificat. Les missions enregistrées et les demandes d’arrêt restent accessibles. Aucune migration automatique de session n’est prévue.
- **Relais prêt mais vidéo absente.** La sonde TCP 8889 vérifie uniquement l’écoute du port. Sur chaque nouveau nœud, contrôlez le certificat, le routage local par Cilium et le passage du média en 8189.
- **Nombre de relais.** Le déploiement initial sans HPA vidéo crée par défaut une réplique. La règle d’anti-affinité interdit deux relais sur le même worker. À mode constant, la configuration conserve le nombre de répliques. En mode manuel, ajustez-le hors diffusion si la taille du pool change. Seul le retour du mode HPA au mode manuel retire le HPA vidéo du projet et ajuste les répliques au nombre de workers. Un HPA tiers en conflit bloque l’opération.
- **Ancien déploiement.** Si un ancien `Deployment` Caddy occupe encore les ports 80 et 443, retirez-le hors diffusion avant d’appliquer le `DaemonSet`. Le remplacement de MediaMTX en mode `Recreate` coupe ses flux. Évitez les redémarrages en boucle en cas de refus de Let’s Encrypt.
- **Nœud du site disparu.** Arrêtez les essais et vérifiez l’inventaire. Une ancienne adresse peut déjà appartenir à un autre serveur. N’y envoyez aucun jeton. La vérification des sessions peut bloquer la reconfiguration si l’ancienne adresse ne figure plus dans le cluster. Pour un environnement jetable, vérifiez la suppression de l’ancien déploiement avant d’en créer un autre.

## Procédure

Choisissez un seul mode de création et de suppression.

- **Déploiement automatique.** Choisissez le [lanceur adapté au poste](REPRENDRE-LE-PROJET.md#commandes-selon-le-poste). Le démarrage installe déjà les deux HPA et la supervision, sans route de charge. Utilisez ensuite les étapes de lecture et les contrôles ci-dessous. Ne rejouez pas les commandes de création, de configuration ni d’installation. Une configuration manuelle peut changer les accès et retirer le HPA vidéo.
- **Déploiement manuel.** Utilisez un cluster temporaire dédié. Suivez les étapes ci-dessous depuis la racine du dépôt, dans PowerShell sous Windows avec Docker Desktop en mode Linux. Conservez le même terminal pour les variables. Exécutez une ligne à la fois et arrêtez-vous à la première erreur.

Dès le début d’une création, des ressources peuvent être facturées, même après un échec.
Les estimations du [script de démarrage](../scripts/demarrer-deploiement.ps1) ne constituent pas des plafonds de facturation. Vérifiez les tarifs et les quotas de votre projet.
Conservez l’état Terraform et prévoyez le [nettoyage manuel](#nettoyage-manuel) avant de commencer.

### Créer et déployer en 10 à 20 min

1. Préparez `infra-kapsule/terraform.tfvars` à partir de [l’exemple](../infra-kapsule/terraform.tfvars.example), sans clé. Vérifiez le projet, l’équipe, la version proposée dans la région et les quotas de trois DEV1-M. Les droits et les contraintes de mot de passe sont dans le [guide de reprise](REPRENDRE-LE-PROJET.md).
2. Vérifiez le contenu local du dossier `infra-kapsule`. Son fichier d’état (`terraform.tfstate`) décrit les ressources que Terraform gère. Si un état, un verrou, un plan ou un kubeconfig existe déjà, rapprochez-le de l’inventaire du projet avant de poursuivre. Ne partagez aucun de ces fichiers.
3. Initialisez Terraform. Consultez la liste des ressources seulement si un état existe déjà.

```powershell
.\scripts\terraform-scaleway.ps1 -Module kapsule init
if (Test-Path -LiteralPath .\infra-kapsule\terraform.tfstate) {
    .\scripts\terraform-scaleway.ps1 -Module kapsule state list
}
```

4. Préparez le plan de création. Saisissez les deux clés Scaleway et le mot de passe PostgreSQL aux invites masquées. Conservez-les pour l’application du plan et la suppression.

```powershell
.\scripts\terraform-scaleway.ps1 -Module kapsule plan -out=creation-manuelle.tfplan
.\scripts\terraform-scaleway.ps1 -Module kapsule show creation-manuelle.tfplan
```

5. Sur un état initial vide, vérifiez la création des six ressources (réseau privé, cluster, pool, base, registre et règles du pare-feu), l’équipe, la région et l’absence de suppression. Appliquez uniquement le plan que vous venez de relire. En cas d’interruption, vérifiez les ressources déjà créées avant toute reprise.

```powershell
.\scripts\terraform-scaleway.ps1 -Module kapsule apply creation-manuelle.tfplan
.\scripts\terraform-scaleway.ps1 -Module kapsule output
```

6. Relevez `cluster_name`, `pool_nodes`, `db_host`, `db_port` et `registry_endpoint`. Téléchargez le kubeconfig de ce cluster depuis la console Kapsule et enregistrez-le dans `.tools\kubeconfig-lol.yaml`. Créez le dossier `.tools` si nécessaire. Vérifiez le contexte, puis le nom et l’IPv4 publique du nœud prêt.

```powershell
.\scripts\kubectl.ps1 config current-context
.\scripts\kubectl.ps1 get nodes -o wide
```

7. Renseignez les trois valeurs de sortie demandées, sans ajouter `https://` au nom du registre. Vérifiez que le registre privé correspond à votre région et à votre équipe. Choisissez une étiquette d’image unique pour chaque version. Utilisez un gestionnaire d’identifiants Docker sur le poste, car la connexion manuelle peut être enregistrée localement.

```powershell
$databaseHost = Read-Host 'db_host'
$databasePort = [int] (Read-Host 'db_port')
$endpoint = Read-Host 'registry_endpoint'
$registry = $endpoint.Split('/')[0]
$image = "$endpoint/lol-watch-web:manuel-$(Get-Date -Format yyyyMMddHHmmss)"
[System.Net.NetworkCredential]::new('', (Read-Host 'Clé secrète Scaleway' -AsSecureString)).Password | docker login $registry -u nologin --password-stdin
docker build -t $image .
docker push $image
```

8. Déployez l’API, le relais et Caddy. Saisissez la clé Riot, trois jetons distincts, le même mot de passe PostgreSQL et la clé secrète Scaleway du registre. Pour les jetons, utilisez de 16 à 256 lettres ASCII, chiffres, tirets ou traits de soulignement. Réutilisez ces mêmes valeurs à chaque configuration. Passez toujours l’image explicitement.
9. Pour un parcours **sans jeu** dès cette étape, ajoutez `-TestStreamOnly` à chaque configuration jusqu’à la fin des essais. Cette option dispense de clé Riot et désactive la recherche de partie. Le démarrage automatique ne propose pas cette option.

```powershell
.\scripts\configure-k8s.ps1 -DatabaseHost $databaseHost -DatabasePort $databasePort -Image $image
.\scripts\kubectl.ps1 rollout status deployment/api -n lol --timeout=3m
.\scripts\kubectl.ps1 rollout status deployment/mediamtx -n lol --timeout=3m
.\scripts\kubectl.ps1 rollout status daemonset/caddy -n lol --timeout=3m
.\scripts\kubectl.ps1 get pods -n lol -o wide
```

10. Vérifiez que les trois composants sont prêts. Dans la suite, remplacez `IP` par l’IPv4 affichée par le script pour le site. Si vous avez ajouté `-Domaine live` à `configure-k8s.ps1`, utilisez `applive-IP.sslip.io` à la place de `app-IP.sslip.io`. Une reconfiguration sans préfixe conserve le nom existant sur la même IP. Contrôlez séparément la réponse du port 30080, puis le certificat et la découverte du relais en HTTPS.

```powershell
Invoke-RestMethod http://IP:30080/health -TimeoutSec 10
Invoke-RestMethod https://app-IP.sslip.io/health -TimeoutSec 10
Invoke-RestMethod https://app-IP.sslip.io/api/public/config -TimeoutSec 10
```

Attendez `status = ok` et au moins une origine vidéo dans `relays`. Connectez-vous à l’administration **en HTTPS** avec `ADMIN_TOKEN`.
Après une reconfiguration, vérifiez les déploiements et l’état du site avant de reprendre une observation.

### Donner l’accès au poste de diffusion

En mode normal, utilisez le site et les lanceurs de la même version. Pour un test sans LoL, passez directement au [parcours de test](#test-sans-jeu).

Après un démarrage automatique, le code existe déjà. En mode manuel, ou pour renouveler un code, **arrêtez d’abord les observations**.
Sur Mac ou Linux, lancez `pwsh -NoProfile -File ./scripts/access-code.ps1`. Depuis Windows, lancez la commande suivante.

```powershell
.\scripts\access-code.ps1
```

Transmettez le contenu du presse-papiers en privé dans les 120 s, avec le [guide du poste](OBSERVER-UNE-PARTIE.md).
Le script demande à Windows d’exclure la copie de l’historique et de la synchronisation. Sur Mac ou Linux, [désactivez ces fonctions](DEPLOYER-DEPUIS-MAC-LINUX.md#préparer-le-poste-une-fois), notamment Handoff. Sur les trois systèmes, le script tente d’effacer le texte au bout de 120 s si la copie est encore en place.
**Chaque renouvellement invalide l’ancien code pour tout le groupe après déploiement.** En cas d’interruption, vérifiez les pods API avant de relancer le script.

- **Génération.** Le script lit le domaine dans `lol-config` et uniquement la clé de publication dans `lol-secrets`. Il génère une clé invitée aléatoire de 32 caractères. Il applique le Secret `lol-guest` par l’entrée standard de kubectl et attend le remplacement des pods API. En mode manuel, il déclenche leur redémarrage. À la fin du démarrage automatique, il actualise aussi leur empreinte de configuration.
- **Contenu.** Le format `LOLWATCH2-` encode `server`, `agentToken` invité, `publishToken` et `expiresAt` en Base64Url réversible. N’insérez jamais un code dans une commande, un rapport ou une capture. Le lanceur lit encore les anciens codes `LOLWATCH1-`. Renouvelez les jetons d’un environnement dont un tel code a circulé, car il peut contenir la clé personnelle `AGENT_TOKEN`.
- **Durée.** Quatre heures à partir de la génération. L’option `-Heures` accepte de 1 à 12. Le serveur vérifie `GUEST_AGENT_TOKEN` et `GUEST_AGENT_EXPIRES_AT` en temps universel (UTC). Une paire incomplète ne donne aucun accès invité.
- **Expiration.** L’API refuse les nouvelles observations avec le statut `401` et `guest_expired`. Une demande encore en attente ne démarre plus avec ce code. La diffusion en cours ne s’arrête pas automatiquement. Le titulaire dispose encore de 30 min pour demander et confirmer l’arrêt. Gardez le même lanceur ouvert et utilisez **S**. Ne comptez pas sur ce délai après une révocation.
- **Publication.** L’expiration du code ne révoque pas la clé commune de publication. MediaMTX vérifie cette clé et, pour `session-…`, l’existence d’une session en démarrage, diffusion ou arrêt. Le chemin spécial `test` permet au lanceur de vérifier la clé seule. Si le code a été divulgué, renouvelez aussi la clé de publication.

### Validation OBS et téléphone

Prévoyez 3 à 5 min. En mode manuel, réalisez ce contrôle avant l’activation du HPA vidéo.

1. Comparez les nœuds et les pods. Vérifiez un Caddy sur chaque nœud éligible et une origine HTTPS par relais prêt dans `/api/public/config`. Vérifiez le certificat de chaque domaine vidéo.
2. Ouvrez le lanceur et saisissez le Riot ID d’un ami en partie. En mode test, utilisez la [fenêtre de test](#test-sans-jeu) et démarrez depuis l’administration.
3. Attendez **Diffusion en cours**. Comparez l’hôte et le chemin OBS à `readUrl` et `whepUrl` sans relever la clé de publication.
4. Scannez le QR sur le réseau mobile. Sur iPhone, vérifiez dans Safari la lecture intégrée muette, puis **Activer le son**. Contrôlez l’image de la carte et le son du jeu seul. Essayez **Ouvrir le lecteur**, **Se connecter** et le lien de secours **Ouvrir le lecteur MediaMTX**.
5. Pour une partie réelle, testez une commande de caméra et comparez le cadrage sur le poste et le téléphone. Si le jeu refuse la commande, vérifiez que la vidéo continue.
6. Appuyez sur **S** dans le lanceur interactif ou choisissez **Arrêter** dans l’administration. Avec l’agent sans invite, utilisez l’administration. Vérifiez l’arrêt OBS et l’état **Terminée**. Pour une partie réelle, vérifiez aussi la fermeture du spectateur et le retour à l’accueil.

**Tester la persistance des sessions.** Sur un cluster d’essai avec un seul pod API, relevez l’identifiant de la session en cours. Avant l’arrêt, supprimez uniquement le pod API après en avoir vérifié le nom. Attendez que Kubernetes le remplace. L’agent peut afficher « Serveur indisponible » pendant cette opération. Retrouvez la même session, puis demandez l’arrêt et vérifiez sa confirmation.

**Deux workers, un seul poste.** En mode manuel sans HPA vidéo et hors diffusion, vous pouvez temporairement limiter MediaMTX à une réplique placée sur le second nœud avec un `nodeSelector` sur `kubernetes.io/hostname`. Notez d’abord le réglage initial. Attendez l’expiration du cache et vérifiez que seule la seconde origine apparaît. Refaites le parcours, arrêtez le flux, retirez le sélecteur temporaire et restaurez le nombre de répliques initial.

### Essai à deux postes

1. En mode normal, partez sans observation en cours. Ouvrez sur A et B les [lanceurs](OBSERVER-UNE-PARTIE.md) reliés au même site. Vérifiez les deux postes dans l’administration.
2. Sur A, observez un ami en partie. Attendez **Diffusion en cours**. Lancez une autre observation sur B. Vous pouvez aussi sélectionner B depuis l’administration si l’ami figure dans la liste du compte connecté sur B.
3. Vérifiez les deux cartes et les deux QR distincts. Avec un relais, comparez les chemins vidéo. Avec deux relais prêts visibles dès le départ, vérifiez que les origines diffèrent.
4. Sur A, appuyez sur **S**. Vérifiez que A passe à **Terminée** et que le jeu, OBS et la lecture sur B continuent.
5. Arrêtez B depuis l’administration. Consignez les heures et les résultats par poste et par relais. Remplacez les adresses par des repères anonymes.

## Supervision et débit des relais

Le cluster adapte séparément la capacité de l’API et celle des relais. Chaque lecteur supplémentaire augmente le débit sortant du relais qui diffuse la partie. Pour une nouvelle session, l’API choisit le relais prêt qui héberge le moins de sessions actives.

| Composant | Mesure | Réaction attendue |
| --- | --- | --- |
| API | Metrics Server fournit la consommation de processeur de chaque pod. | Le HPA ajuste le nombre de pods entre 1 et 6 pour viser en moyenne 60 % des 100 mCPU demandés par pod. |
| Vidéo | Prometheus mesure le débit sortant de chaque relais. Prometheus Adapter expose `lol_relay_bps` à Kubernetes. | Le HPA peut demander jusqu’à 3 relais pour viser 4 Mbit/s en moyenne par pod. Il ne réduit pas automatiquement leur nombre. |
| Pool de workers | Un pod attend une place, par exemple quand chaque nœud héberge déjà un relais. | Kapsule peut ajouter un worker dans la limite de 3. Le nouveau relais accueille de nouvelles sessions. Les lecteurs déjà connectés restent sur leur relais initial. |

Helm installe deux ensembles de ressources (*charts*) sous les noms `mon` et `adapt`. Chaque installation nommée est une *release*. Les définitions de ressources personnalisées (CRD) permettent à Kubernetes de reconnaître de nouveaux types d’objets.
L’opérateur Prometheus lit ces objets pour configurer la collecte et l’évaluation des règles.

### Installer la supervision et ouvrir Prometheus

Comptez 3 à 10 min par chart. Utilisez un compte autorisé à gérer les rôles de cluster et les CRD.
Évitez toute installation concurrente de l’opérateur pendant l’inventaire des [dix CRD du chart](https://github.com/prometheus-community/helm-charts/blob/kube-prometheus-stack-96.2.1/charts/kube-prometheus-stack/README.md#uninstall-helm-chart).
Le script crée `obs` avec le label `lol-watch-monitoring=true`. Il refuse un espace préexistant sans ce label.

En mode manuel, choisissez un mot de passe réservé à la supervision, de 16 caractères minimum et [72 octets UTF-8 maximum pour bcrypt](https://pkg.go.dev/golang.org/x/crypto/bcrypt#GenerateFromPassword).
Saisissez-le à l’invite masquée. Après un démarrage automatique, sautez cette commande.

```powershell
.\scripts\install-monitoring.ps1
```

Le script fournit le mot de passe par l’entrée standard à Caddy pour calculer son empreinte bcrypt.
Il transmet ensuite les Secrets `obs/grafana-admin` et `lol/prometheus-auth` à kubectl par l’entrée standard.
Le second contient uniquement l’empreinte. Helm reçoit le numéro de version du premier pour remplacer le pod Grafana si nécessaire.

[Helm 3.22.2](../scripts/helm.ps1) installe dans cet ordre les deux releases du [dépôt Prometheus Community](https://prometheus-community.github.io/helm-charts). Il attend jusqu’à 10 min par release.

| Release | Chart et valeurs | Rôle |
| --- | --- | --- |
| `mon` | [kube-prometheus-stack 96.2.1](../k8s/monitoring/kps-values.yaml) | Opérateur, Prometheus, Grafana, kube-state-metrics et node-exporter. Alertmanager, règles et tableaux de bord génériques désactivés. |
| `adapt` | [prometheus-adapter 5.4.4](../k8s/monitoring/adapter-values.yaml) | Publication de `lol_relay_bps` par pod dans l’API des métriques personnalisées. La série apparaît après le premier calcul de la [règle de débit](#enregistrer-le-débit). |

Contrôlez les deux releases, l’état des pods et l’absence de demande de volume persistant (PVC) dans `obs`.

```powershell
.\scripts\helm.ps1 list -n obs
.\scripts\kubectl.ps1 get pods,svc,pvc -n obs
.\scripts\kubectl.ps1 wait --for=condition=Ready pod -l app.kubernetes.io/name=prometheus -n obs --timeout=3m
```

**Accès depuis un ordinateur ou un téléphone.** Reprenez les adresses affichées. Seul Caddy sur le nœud du site dessert ces deux services internes de `obs`.

| Adresse | Connexion | Destination dans `obs` |
| --- | --- | --- |
| `https://prometheus-IP.sslip.io/targets` | Fenêtre d’authentification du navigateur, gérée par Caddy | `prometheus-operated:9090` |
| `https://grafana-IP.sslip.io` | Formulaire de connexion de Grafana | `mon-grafana:80` |

Utilisez **admin** et le même mot de passe Grafana pour les deux adresses.
Ce compte donne des droits d’administration dans Grafana. Réservez-le aux responsables.
En cas de transfert, transmettez le mot de passe par un canal privé, séparément des liens.

1. Dans une fenêtre privée, ouvrez **Targets** sur Prometheus. Sans identifiants, vérifiez la demande de connexion (statut `401`).
2. Connectez-vous. Vérifiez qu’au moins une cible Kubernetes est **UP**, par exemple kubelet ou kube-state-metrics. Sur téléphone, interrogez la série `up` dans le langage de requête PromQL.
3. Si un service prêt reste inaccessible, vérifiez les règles réseau en sortie de `lol` et en entrée de `obs`. Une erreur 502 peut indiquer un service indisponible. Sans le Secret `prometheus-auth` au démarrage de Caddy, les deux domaines répondent 503.

**Protection de Prometheus.** Caddy impose [l’authentification HTTP](https://caddyserver.com/docs/caddyfile/directives/basic_auth), puis retire l’en-tête `Authorization` avant transmission.
Il autorise `GET`, `HEAD` et les requêtes `POST` sur `/api/v1/query*`. Il bloque `/api/v1/admin` et ses sous-chemins.
L’API d’administration de Prometheus est désactivée. Le rechargement par signal (`ProcessSignal`) évite le [rechargement via HTTP](https://github.com/prometheus-operator/prometheus-operator/blob/v0.95.2/pkg/prometheus/promcfg.go#L1177-L1179).

**Changement d’accès.** Hors diffusion, relancez l’installation avec le nouveau mot de passe pour renouveler les deux accès.
Un changement dans Grafana seul laisse l’ancien mot de passe sur Prometheus. Le remplacement de Caddy recharge le Secret d’authentification et restaure les certificats sauvegardés sur cette IP.
Si la configuration du domaine a changé, vérifiez d’abord les adresses dans `lol-config`. Relancez ensuite l’installation pour actualiser les adresses de Helm.

**Tunnel local facultatif.** Dans un autre terminal, lancez la redirection vers Prometheus, puis ouvrez `http://localhost:9090/targets`.

```powershell
.\scripts\prometheus.ps1
```

La redirection rejoint directement `svc/prometheus-operated` sur 9090 sans passer par l’authentification de Caddy.
Les tunnels Prometheus et Grafana n’écoutent que sur la boucle locale du poste. L’écoute sur toutes les interfaces reste interne au conteneur de redirection.
Fermez avec Ctrl+C. Relancez la commande si le pod est remplacé.

**Ressources.** Le kubelet fournit les mesures cAdvisor du conteneur `api` dans `lol`. Le composant kube-state-metrics suit les déploiements et les HPA de cet espace.
Le chart ignore les cibles inaccessibles du plan de contrôle géré (controller-manager, scheduler, etcd) et kube-proxy remplacé par Cilium.
Sur un nœud de trois processeurs virtuels et 4 Go, surveillez les redémarrages et, si Metrics Server est disponible, la consommation des pods.

```powershell
.\scripts\kubectl.ps1 top pods -n obs
```

La rétention de Prometheus est limitée à six heures. Le stockage des mesures de Prometheus et des modifications locales de Grafana est éphémère. Exportez vos résultats avant un remplacement des pods.

### Découvrir chaque relais

Prévoyez 1 à 2 min. Le lanceur kubectl ne monte aucun fichier de manifeste.
En mode manuel, transmettez le contenu YAML par l’entrée standard avec le même gestionnaire de champs que le script de configuration.

```powershell
.\scripts\kubectl.ps1 get crd podmonitors.monitoring.coreos.com prometheusrules.monitoring.coreos.com
Get-Content -Raw -Encoding UTF8 k8s\podmonitor.yaml | .\scripts\kubectl.ps1 apply --server-side --field-manager=lol-watch -n lol -f -
.\scripts\kubectl.ps1 get podmonitor mediamtx -n lol
.\scripts\kubectl.ps1 get pods -n lol -l app=mediamtx -o wide
```

Dans **Targets**, vérifiez que chaque relais apparaît **UP**. Comparez les noms des pods au résultat de cette requête PromQL.

```promql
up{namespace="lol",pod=~"mediamtx-.*"}
```

La valeur 1 indique une collecte réussie. Une cible absente de la découverte ne produit aucune série.
Le [PodMonitor](../k8s/podmonitor.yaml) porte le label `release: mon`. Il sélectionne les pods `app: mediamtx` dans `lol`.
Prometheus lit `/metrics` toutes les 15 s sur le port `metrics` (9998), sans port hôte, Service public ni règle de pare-feu.

Seule l’action `metrics` est exclue de l’authentification de MediaMTX via HTTP.
Les actions `publish` et `read` passent par `/api/media/auth`. Vérifiez séparément que la lecture WebRTC fonctionne.

### Ouvrir Grafana et exporter le tableau de bord

Prévoyez 2 à 3 min. Connectez-vous à `https://grafana-IP.sslip.io` avec le compte `admin` et le mot de passe de supervision.
Dans **Tableaux de bord**, ouvrez **LoL Watch — API et relais**.
Grafana utilise cette adresse HTTPS comme racine. L’inscription, l’accès anonyme et l’intégration dans un cadre externe sont désactivés.

```powershell
.\scripts\kubectl.ps1 get configmap -n obs -l grafana_dashboard=1
```

Le conteneur auxiliaire de Grafana charge le [JSON versionné](../k8s/monitoring/dashboard-lol-watch.json) depuis la ConfigMap `dashboard-lol-watch` marquée `grafana_dashboard=1`.
La source Prometheus a pour identifiant `prometheus`. Les services de consultation restent internes et ne nécessitent pas d’Ingress.

**Tunnel local facultatif.** Lancez la commande dans un terminal dédié. Le port 3000 du poste rejoint le port 80 de `svc/mon-grafana`.

```powershell
.\scripts\grafana.ps1
```

Ouvrez `http://localhost:3000/d/lol-watch/lol-watch-api-et-relais`.
Si le navigateur refuse le cookie de session sécurisé sur `http://localhost:3000` ou revient à l’écran de connexion, utilisez l’adresse HTTPS.
Conservez les paramètres `Secure` et `SameSite=Strict`.

Vérifiez les six séries temporelles sur les dix dernières minutes, actualisées toutes les 15 s.
Attendez plusieurs collectes. Les panneaux HPA et débit enregistré se remplissent une fois les objets correspondants créés.

| Panneau | Lecture attendue |
| --- | --- |
| CPU par pod | `1000 * sum by (pod) (rate(container_cpu_usage_seconds_total{namespace="lol",container="api"}[2m]))`. Seuil à 60 mCPU. |
| Débit sortant par relais | `8 * sum by (pod) (rate(paths_outbound_bytes{namespace="lol"}[1m]))` en bit/s. Seuil à 4 000 000. |
| Pods disponibles | `kube_deployment_status_replicas_available{namespace="lol",deployment="api"}`. |
| Répliques demandées | `kube_horizontalpodautoscaler_status_desired_replicas{namespace="lol"}` par HPA. |
| Débit enregistré | `lol_relay_bps{namespace="lol"}` par pod, y compris les relais au repos. |
| État de collecte | `up` par cible. 0 en échec et 1 en succès. |

Exportez le JSON depuis le menu de partage du tableau en gardant la source locale.
Pour conserver les mesures après la suppression du cluster, exportez les données des panneaux séparément.

### Essai facultatif de charge de l’API

Réservez cet essai à un cluster de test déployé manuellement, avant d’activer le HPA vidéo.
N’exposez la route publique de charge que pendant l’essai. Arrêtez les diffusions avant la reconfiguration.
Gardez Grafana ouvert et laissez le tunnel actif si vous l’utilisez.
Le HPA de l’API reçoit les mesures de **Metrics Server**. Prometheus permet de comparer les mesures et les répliques.

1. Vérifiez que Metrics Server répond.

```powershell
.\scripts\kubectl.ps1 top pods -n lol
```

Si le message « Metrics API not available » persiste, contrôlez d’abord l’installation existante et les droits sur le cluster.
Pour un cluster dédié dépourvu de ce composant, vous pouvez consulter le [manifeste de Metrics Server 0.8.0](https://github.com/kubernetes-sigs/metrics-server/releases/download/v0.8.0/components.yaml).
Vérifiez sa compatibilité avant toute installation.

2. Activez le HPA et la route de charge. Si vous avez choisi le mode sans jeu, incluez également `-TestStreamOnly` ici et à l’étape 5.

```powershell
.\scripts\configure-k8s.ps1 -DatabaseHost $databaseHost -DatabasePort $databasePort -Image $image -WithAutoscaling -WithLoadTest
.\scripts\kubectl.ps1 rollout status deployment/api -n lol --timeout=3m
.\scripts\kubectl.ps1 get hpa -n lol
```

3. Attendez une mesure CPU à la place de `<unknown>`. Vérifiez la cible de 60 %, le minimum d’un pod et le maximum de six. Dans un autre terminal, démarrez le [suivi du HPA](../scripts/watch-hpa.ps1). Le script ajoute ses observations à `.tools\hpa-observations.log` avec une pause de 15 s entre deux relevés.

```powershell
.\scripts\watch-hpa.ps1 -Minutes 20
```

4. Dans le premier terminal, lancez [k6 1.4.2](../scripts/k6.ps1) dans Docker. La charge monte à cinq utilisateurs virtuels en 1 min, puis à vingt en 3 min et redescend à zéro en 30 s.

```powershell
.\scripts\k6.ps1 -Url https://app-IP.sslip.io/api/public/load
```

5. Notez l’heure de fin de k6. Pour mesurer la descente sans perturber les pods, surveillez le retour à un seul pod avant de reconfigurer. Gardez cette route publique sous surveillance pendant toute la mesure. Désactivez-la dès la fin des relevés ou en cas d’échec. Conservez le HPA de l’API.

```powershell
.\scripts\configure-k8s.ps1 -DatabaseHost $databaseHost -DatabasePort $databasePort -Image $image -WithAutoscaling
.\scripts\kubectl.ps1 rollout status deployment/api -n lol --timeout=3m
```

Comparez la consommation de processeur et le nombre de pods avant, pendant et après k6. Le démarrage de .NET peut suffire à déclencher la création de plusieurs pods avant la première requête de charge.
Attendez une consommation stable pour distinguer cet effet de celui de k6. La réduction du nombre de pods peut se faire par paliers. Kubernetes détermine le délai de stabilisation en l’absence de valeur dans le manifeste.

La ligne à 60 mCPU correspond à 60 % des 100 mCPU demandés par pod.
Le HPA raisonne sur une moyenne entre pods. Les courbes Grafana par pod sont lissées sur deux minutes et peuvent différer des mesures du HPA.
Le déploiement API omet le champ `replicas` pour laisser le HPA le piloter. Tous les pods servent les mêmes sessions PostgreSQL.

La [route de charge](../src/LoLWatch.Web/Program.cs) effectue 100 000 calculs SHA-256 sans appel à Riot, sans entrée et sans stockage.
Elle n’existe que lorsque `LOAD_TEST_ROUTE=true`. Elle échappe à la limitation de débit appliquée aux routes protégées pour permettre la charge depuis un même poste.
Vérifiez qu’elle renvoie le statut `404` après la désactivation.

### Enregistrer le débit

Prévoyez 1 à 2 min. En mode manuel, appliquez la règle de calcul.

```powershell
Get-Content -Raw -Encoding UTF8 k8s\debit.yaml | .\scripts\kubectl.ps1 apply --server-side --field-manager=lol-watch -n lol -f -
.\scripts\kubectl.ps1 get prometheusrule debit -n lol
```

Dans **Rules** sur le site Prometheus, ou sur `http://localhost:9090/rules` avec le tunnel, vérifiez l’état du groupe `lol.relais`.
Interrogez la série suivante.

```promql
lol_relay_bps{namespace="lol"}
```

Chaque relais collecté doit avoir une valeur, normalement zéro au repos. L’opérateur sélectionne le PodMonitor et la PrometheusRule de `lol` par le label `release: mon`.
[MediaMTX 1.21.3](https://github.com/bluenviron/mediamtx/blob/v1.21.3/internal/metrics/metrics.go#L297-L326) expose le compteur `paths_outbound_bytes`.
La [règle](../k8s/debit.yaml) calcule sa variation par seconde sur une minute, additionne les chemins par espace de noms et pod, puis multiplie par huit pour obtenir des bits.
Si le débit manque, la branche `or` fournit zéro uniquement pour une cible dont `up` vaut 1. Diagnostiquez les cibles en panne dans **Targets**.

### Vérifier Prometheus Adapter

Prévoyez 1 à 3 min. Vérifiez la disponibilité du service d’API puis lisez les mesures.

```powershell
.\scripts\kubectl.ps1 get apiservice v1beta1.custom.metrics.k8s.io
.\scripts\custom-metrics.ps1
```

Pour afficher la réponse brute, utilisez la requête équivalente.

```powershell
.\scripts\kubectl.ps1 get --raw "/apis/custom.metrics.k8s.io/v1beta1/namespaces/lol/pods/*/lol_relay_bps"
```

Attendez `Available=True` et une entrée par pod MediaMTX dans `items`, avec le nom du pod et la valeur en bit/s.
Si la liste est vide ou si une erreur apparaît, attendez le prochain cycle de découverte (1 min). Vérifiez ensuite Prometheus et les journaux de `adapt`.

L’adaptateur interroge le service interne `prometheus-operated.obs.svc` sur le port 9090 en HTTP.
Sa règle personnalisée relie les labels `namespace` et `pod` aux ressources Kubernetes et prend le maximum par groupe.
Le HPA de l’API continue à utiliser Metrics Server.

### Activer le HPA vidéo

Prévoyez 4 à 8 min. Terminez toute session avant la reconfiguration.
Vérifiez qu’un seul nœud est prêt au début de l’essai. Après k6, attendez le retour à un seul nœud si le pool a grandi.
En mode manuel, activez les deux HPA et le mode de test.

```powershell
.\scripts\kubectl.ps1 get nodes -o wide
.\scripts\configure-k8s.ps1 -DatabaseHost $databaseHost -DatabasePort $databasePort -Image $image -WithAutoscaling -WithVideoAutoscaling -TestStreamOnly
.\scripts\kubectl.ps1 rollout status deployment/api -n lol --timeout=3m
.\scripts\kubectl.ps1 rollout status deployment/mediamtx -n lol --timeout=3m
.\scripts\kubectl.ps1 rollout status daemonset/caddy -n lol --timeout=3m
.\scripts\custom-metrics.ps1
.\scripts\kubectl.ps1 get hpa -n lol
```

L’option `-WithVideoAutoscaling` vérifie les CRD, réapplique le PodMonitor et la règle de débit, puis active le [HPA vidéo](../k8s/hpa-video.yaml).
La cible `4M` représente **4 000 000 bit/s en moyenne par pod**. Le HPA maintient entre une et trois répliques.
La réduction automatique est désactivée pour éviter de retirer un relais en cours de diffusion.
Conservez cette option à chaque configuration qui doit laisser le HPA vidéo actif.
L’option `-WithAutoscaling` active indépendamment le HPA de l’API.

Dans un terminal dédié, démarrez les relevés **avant** les lecteurs.
Laissez tourner jusqu’à la confirmation des deux relais, puis arrêtez avec Ctrl+C.
Le fichier reste dans `.tools` hors Git. Les adresses qu’il contient doivent rester privées.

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

### Test sans jeu

Le mode `TEST_STREAM_ONLY=true` permet de diffuser une fenêtre de test sans lancer LoL.
Utilisez l’agent sans invite de saisie du Riot ID. Vous aurez besoin des jetons d’agent et de publication choisis manuellement.
Si vous arrivez ici depuis le [guide du test de diffusion](TEST-DIFFUSION.md), commencez par le [déploiement manuel](#procédure) avec l’option `-TestStreamOnly`.

1. Sur le poste Windows de diffusion, ouvrez `https://app-IP.sslip.io/test-source.html` dans une fenêtre séparée.
2. Suivez la [préparation de la capture OBS](TEST-DIFFUSION.md#choisir-la-fenêtre-capturée). Capturez uniquement cette fenêtre dans la scène **LoL Watch**. Gardez-la visible.
3. Depuis la racine du dépôt, lancez l’agent. Saisissez les mêmes `AGENT_TOKEN` et `MEDIAMTX_PUBLISH_TOKEN` que lors de la configuration.

```powershell
.\dev\agent.cmd --server https://app-IP.sslip.io
```

4. Connectez-vous à l’administration avec `ADMIN_TOKEN`. Attendez l’apparition du poste et sélectionnez-le. Cliquez sur **Tester la diffusion** et attendez **Diffusion en cours**.
5. Pour un simple essai, vérifiez l’horloge et la tonalité, puis cliquez sur **Arrêter**. Pour tester l’ajout d’un relais, gardez cette session active.

### Provoquer la demande d’un deuxième relais

1. Ouvrez le QR ou le lien de la **même session** sur plusieurs téléphones ou onglets. Démarrez effectivement chaque lecture. Notez l’heure et le relais initial.
2. Prévoyez deux ou trois lecteurs à titre indicatif. Une lecture 720p peut représenter 2 à 4 Mbit/s. Laissez se remplir la fenêtre de mesure d’une minute. Ajustez le nombre de lecteurs pour viser **5 à 7 Mbit/s au total**.
3. Près de 4 Mbit/s, le débit peut rester dans la tolérance du HPA. Au-delà de 8 Mbit/s, il peut demander directement trois relais.
4. Si le débit reste insuffisant, adaptez temporairement `averageValue` sur une copie de travail du manifeste, par exemple `2M` pour environ 3 Mbit/s observés. Appliquez uniquement le HPA. Consignez le seuil. Restaurez ensuite `4M` et réappliquez le fichier. Le seuil du tableau de bord Grafana reste à 4 Mbit/s.

```powershell
# Uniquement après un changement de seuil ou pour rétablir le seuil initial
Get-Content -Raw -Encoding UTF8 k8s\hpa-video.yaml | .\scripts\kubectl.ps1 apply --server-side --field-manager=lol-watch -n lol -f -
```

Vérifiez les décisions du HPA et les événements de placement.

```powershell
.\scripts\kubectl.ps1 describe hpa mediamtx -n lol
.\scripts\kubectl.ps1 get events -n lol --field-selector=reason=FailedScheduling
```

Avec un seul nœud, le deuxième pod doit attendre (`Pending`) en raison de l’anti-affinité par `kubernetes.io/hostname` et des ports hôte occupés.
L’ajustement automatique du pool est déjà actif. Cette attente peut être brève.
Si un second nœud dispose déjà de la capacité nécessaire, Kubernetes peut y placer le nouveau relais immédiatement.

### Observer le nouveau nœud et les sessions

Prévoyez 3 à 10 min. Comparez les mesures et l’annuaire de l’application.

```powershell
.\scripts\kubectl.ps1 get nodes -o wide
.\scripts\kubectl.ps1 get pods -n lol -o wide
.\scripts\kubectl.ps1 get events -n lol '--sort-by=.metadata.creationTimestamp'
.\scripts\kubectl.ps1 get hpa mediamtx -n lol
.\scripts\custom-metrics.ps1
Invoke-RestMethod https://app-IP.sslip.io/api/public/config -TimeoutSec 10
```

1. Vérifiez deux relais `Ready` sur deux nœuds distincts, chacun avec Caddy et une IPv4 publique.
2. Contrôlez les deux cibles **UP**, les deux valeurs de débit et, après le cache de 15 s, les deux origines dans `relays`. Le second relais peut rester à zéro.
3. Vérifiez le certificat du second domaine vidéo. Confirmez que la lecture initiale continue et que les adresses `readUrl`, `whepUrl` et la destination du QR restent inchangées.
4. Gardez la première diffusion active. Sur un deuxième poste, reprenez le [test sans jeu](#test-sans-jeu) avec le même site. Dans l’administration, choisissez ce poste et lancez la seconde session. Vérifiez qu’elle utilise le relais libre.
5. Ouvrez le second QR et vérifiez les deux flux. Arrêtez la première session sans interrompre la seconde. Arrêtez ensuite la seconde avant de fermer les agents.

Le [pool Terraform](../infra-kapsule/main.tf) démarre à un nœud et peut atteindre trois nœuds.
Le réglage `ignore_changes = [size]` évite que Terraform ramène le pool à sa taille initiale.
La [sortie pool_nodes](../infra-kapsule/outputs.tf) reflète le dernier état Terraform enregistré. Utilisez les commandes Kubernetes ci-dessus pour le suivi en direct.

Les règles ciblent `scaleway_k8s_pool.workers.security_group_id` pour le pool entier.
Comparez dans la console les groupes de sécurité des deux instances.
Contrôlez les ouvertures de TCP 80, 443, 8189 et 30080, d’UDP 8189 et l’absence d’ouverture publique de 9998.

Si le cluster sert ensuite à une vraie observation, repassez au mode normal hors diffusion.
L’absence de `-TestStreamOnly` rétablit `TEST_STREAM_ONLY=false` et la saisie de la clé Riot.

```powershell
.\scripts\configure-k8s.ps1 -DatabaseHost $databaseHost -DatabasePort $databasePort -Image $image -WithAutoscaling -WithVideoAutoscaling
```

### Diagnostiquer la montée en charge

Si le relais attendu n’apparaît pas, contrôlez d’abord la mesure de débit, puis la décision du HPA et le placement du pod.

| Symptôme | Vérification |
| --- | --- |
| Le débit est absent dans Prometheus. | Contrôlez la [cible MediaMTX](#découvrir-chaque-relais) et la [règle de calcul](#enregistrer-le-débit). Un relais au repos et collecté doit afficher zéro. |
| La série existe dans Prometheus mais le HPA ne reçoit aucune valeur. | Vérifiez [Prometheus Adapter](#vérifier-prometheus-adapter) et comparez les noms des pods dans les deux API. |
| Le HPA demande deux relais mais un seul est prêt. | Cherchez un pod `Pending`, les événements de placement et une éventuelle limite de capacité ou de quota du pool. |
| Deux relais sont prêts mais un seul reçoit du trafic. | Contrôlez les deux origines dans `relays`, puis créez une autre session depuis un deuxième poste. Ouvrir à nouveau le premier QR réutilise le premier relais. |

Après l’essai, vérifiez que Terraform ne propose pas de redimensionner le pool. Contrôlez séparément le nombre de workers et de relais dans Kubernetes.

```powershell
.\scripts\terraform-scaleway.ps1 -Module kapsule plan
.\scripts\kubectl.ps1 get hpa -n lol
.\scripts\kubectl.ps1 get pods -n lol -o wide
.\scripts\kubectl.ps1 get nodes -o wide
```

Aucune modification de ressource n’est attendue. Les IP de `pool_nodes` peuvent changer dans les sorties.

Pour comparer les essais, conservez le débit, le nombre de lecteurs, le seuil utilisé et le délai entre la demande et la disponibilité du nouveau relais. Exportez les courbes utiles avant de supprimer la supervision, car l’export JSON du tableau ne contient aucune mesure.
Avant tout partage, masquez les jetons, QR, liens privés, adresses et identifiants. Excluez les plans, l’état Terraform, le kubeconfig et les sauvegardes.

## Nettoyage manuel

Prévoyez 5 à 15 min. Si vous avez utilisé le démarrage automatique, suivez les [instructions de suppression du déploiement](DEPLOYER-SUR-SCALEWAY.md#supprimer-le-déploiement).
En mode manuel, arrêtez les diffusions, les relevés et les redirections.
Relisez le contexte du cluster et les noms avant de supprimer quoi que ce soit. Les opérations suivantes concernent uniquement un cluster dédié à ce projet.

```powershell
.\scripts\kubectl.ps1 config current-context
.\scripts\kubectl.ps1 get namespace obs lol --ignore-not-found
.\scripts\kubectl.ps1 get pods -n lol -o wide
```

Après vérification, retirez les HPA puis la supervision. Contrôlez le résultat avant de supprimer l’espace de noms applicatif et les permissions du cluster.

```powershell
.\scripts\kubectl.ps1 delete hpa mediamtx api -n lol --ignore-not-found
.\scripts\install-monitoring.ps1 -Uninstall
.\scripts\kubectl.ps1 delete namespace lol --ignore-not-found --timeout=5m
.\scripts\kubectl.ps1 delete clusterrolebinding lol-node-reader --ignore-not-found
.\scripts\kubectl.ps1 delete clusterrole lol-node-reader --ignore-not-found
.\scripts\kubectl.ps1 get namespace obs lol --ignore-not-found
.\scripts\kubectl.ps1 get crd -l lol-watch-monitoring=true
```

Vérifiez la disparition des HPA, des releases `adapt` et `mon`, des espaces `obs` et `lol` et des CRD créées par le projet.

- Le script retire `lol/prometheus-auth` et redémarre Caddy si nécessaire. Il demande ensuite à Helm de désinstaller `adapt` et `mon` dans `obs`.
- [Helm conserve les CRD](https://helm.sh/docs/chart_best_practices/custom_resource_definitions/). À l’installation, le script marque les nouvelles définitions de `monitoring.coreos.com`. Au retrait, il supprime les objets du projet associés à ces définitions puis vérifie que les types marqués ne contiennent plus d’objets dans aucun espace de noms. S’il en reste, vérifiez leur propriétaire avant de relancer.
- Le retrait de `obs` efface aussi le Secret de Grafana et le tableau de bord. Le script tente alors de supprimer les volumes Docker locaux `lol-watch-helm-cache` et `lol-watch-helm-config`. Contrôlez-les en cas d’alerte.

Préparez le plan de suppression **même après une création partielle**. Si le cluster manque ou ne répond plus, vérifiez l’inventaire et l’état local avant de poursuivre avec Terraform.

```powershell
.\scripts\terraform-scaleway.ps1 -Module kapsule plan -destroy -out=suppression-manuelle.tfplan
.\scripts\terraform-scaleway.ps1 -Module kapsule show suppression-manuelle.tfplan
```

Relisez le projet, les noms et chaque suppression. Attendez six ressources pour un déploiement complet, éventuellement moins après une interruption.
Appliquez uniquement le plan vérifié. Déconnectez le registre utilisé à la création.

```powershell
.\scripts\terraform-scaleway.ps1 -Module kapsule apply suppression-manuelle.tfplan
.\scripts\terraform-scaleway.ps1 -Module kapsule state list
docker logout $registry
```

Contrôlez la réussite de la commande de vérification et l’absence de toute ligne de ressource.
[Contrôlez ensuite la facturation](REPRENDRE-LE-PROJET.md#contrôler-la-facturation).
Après vérification, effacez le kubeconfig et les plans de ce déploiement. Traitez les sauvegardes d’état comme des secrets.

## Mettre à jour le déploiement

Utilisez le poste qui a servi au déploiement et son moteur Docker local. Sur Mac ou Linux, lancez `bash cloud/mettre-a-jour.sh` à la place du fichier Windows ci-dessous.
Vérifiez le dépôt Git, le commit courant et le cluster désigné par `.tools\kubeconfig-lol.yaml`.
Gardez les lanceurs, OBS et les lecteurs ouverts. Depuis la racine du dépôt, lancez la mise à jour.

```powershell
.\cloud\mettre-a-jour.cmd
```

Le [script de mise à jour](../scripts/mettre-a-jour.ps1) examine les déploiements, la configuration, les deux HPA et les accès déjà en place.
Il indique les composants à remplacer et les états des diffusions.
Il vérifie que l’adresse du site appartient encore au cluster avant de consulter `GET /api/admin/sessions` en HTTPS avec le jeton de `lol-secrets`.
En cas d’indisponibilité de l’ancien site lors d’un **changement de nom explicite** (`-Domaine live`), le script tente la même lecture dans le pod API. Cette solution de secours nécessite le droit `pods/exec` du compte de déploiement et les commandes `timeout`, `bash` et `cat` dans l’image API. La requête authentifiée reste sur `127.0.0.1:8080`. Si le contrôle échoue, l’opération s’arrête. Vérifiez le kubeconfig, le domaine, le certificat et la disponibilité du site.

| Changement détecté | Effet attendu |
| --- | --- |
| Aucun changement des modèles de pods | « Aucun redémarrage nécessaire ». La construction et la publication de l’image ont quand même lieu. Les pods existants sont conservés. |
| Site ou API | Kubernetes prépare un nouveau pod, attend la sonde `/health` puis retire l’ancien. Prévoyez la capacité d’un pod supplémentaire (`maxSurge: 1`, `maxUnavailable: 0`). PostgreSQL conserve les sessions. |
| Caddy | Les lecteurs déjà connectés échangent directement avec le relais sur 8189. Les nouveaux chargements et les échanges de connexion peuvent attendre pendant la restauration ou la première émission. |
| Changement de `APP_DOMAIN` par `-Domaine` | MediaMTX doit autoriser la nouvelle origine. Le relais et Caddy sont remplacés. Arrêtez les directs avant la commande, puis [renouvelez le code invité](#donner-laccès-au-poste-de-diffusion) pour distribuer la nouvelle adresse. |
| Supervision | Le tableau de bord est comparé séparément. Helm compare les valeurs de `mon` et `adapt` et met à jour uniquement les releases concernées. Grafana réutilise `obs/grafana-admin`. L’empreinte de Prometheus est conservée. Si `obs` est absent, la supervision reste absente. |
| MediaMTX | Un remplacement des relais coupe les flux. En présence d’une session `Starting`, `Streaming` ou `Stopping`, le script sort avec le code 1 avant construction, publication ou écriture dans le cluster. Une session `Queued` seule ne bloque pas. |

**En cas de blocage MediaMTX, attendez la fin des diffusions.**
Évitez toute nouvelle observation pendant l’intervention. Si vous acceptez explicitement la coupure de tous les flux concernés, utilisez l’option suivante.

```powershell
.\cloud\mettre-a-jour.cmd -AccepterCoupure
```

Cette option ne contourne pas un échec de lecture des sessions.
Si le remplacement est prévu, le script contrôle de nouveau les sessions après publication de l’image, avant la première écriture dans le cluster.
Une diffusion commencée pendant la construction peut donc bloquer l’application.

### Ce qui change ou reste en place

- **Image.** Le [démarrage](../scripts/demarrer-deploiement.ps1) utilise les fichiers du dossier de travail. La mise à jour construit le web à partir des fichiers du **commit Git courant**. Les modifications locales du site en sont exclues. Les manifestes et valeurs Helm viennent du dossier de travail dans les deux cas.
- **Étiquette.** Les deux commandes utilisent `sAAAAMMJJ-<identifiant court du commit>`. Un même commit le même jour donne la même étiquette. Des fichiers locaux différents au premier démarrage peuvent donc produire un contenu différent sous ce nom sans provoquer de remplacement du pod. Partez d’une copie propre.
- **Registre.** L’adresse provient de l’image API en service. La clé de `lol/scw-registry` doit autoriser la publication. Elle passe par l’entrée standard de la connexion Docker. Le [gestionnaire d’identifiants dédié](../scripts/docker-credential-lolwatch.ps1) ignore le stockage et fournit la clé au seul registre concerné pendant la publication, via un canal local limité au compte de l’utilisateur.
- **Configuration.** Le script conserve les données de `lol-config`, `lol-secrets` et `scw-registry`, les deux modes HPA, le mode test, la route de charge et le plafond des sessions. Un HPA vidéo actif est réappliqué sans suppression ni redimensionnement manuel.
- **Accès.** La mise à jour ne lance pas Terraform. Elle ne demande aucune clé, ne touche pas au presse-papiers et ne prolonge ni le code invité ni la clé Riot. Elle ne met pas à jour les agents déjà ouverts.
- **Empreintes.** [Le calcul par composant](../scripts/k8s-components.ps1) prend en compte le modèle de pod, ses images, ses fichiers montés et les paramètres dont il dépend. L’annotation `lol-watch/config-hash` contient une empreinte globale. Les valeurs des Secrets et leurs empreintes individuelles ne sont pas affichées. Sur un ancien déploiement sans annotation, le script compare d’abord le modèle et les fichiers montés par une simulation côté serveur. Si rien ne change, il reporte l’ajout de l’annotation au prochain remplacement utile.

Attendez « Mise à jour terminée » après le suivi des composants remplacés et le contrôle HTTPS de `/health`.
Contrôlez la même session sur téléphone et ouvrez un second lecteur. Vérifiez qu’aucun nouveau code n’est demandé avant l’échéance.
Un échec après application peut laisser un déploiement en cours. Contrôlez les pods et les événements avant de relancer.

## Contrôles hors cluster

Le [guide de développement](REPRENDRE-LE-PROJET.md) explique les prérequis et les contrôles généraux.
Les scénarios suivants utilisent des données fictives. Sur Mac ou Linux, remplacez les commandes Windows par [leurs équivalents Bash](REPRENDRE-LE-PROJET.md#commandes-selon-le-poste) avec les mêmes options.
Conservez l’option `-Simulation`. Elle évite les appels au fournisseur et au cluster, ainsi que l’écriture des plans, du kubeconfig et du presse-papiers.

```powershell
.\cloud\demarrer.cmd -Simulation
.\cloud\demarrer.cmd -Simulation -GenerationSimulation N
.\cloud\demarrer.cmd -Simulation -ReponseSimulation N
.\cloud\demarrer.cmd -Simulation -ClusterPresentSimulation
.\cloud\mettre-a-jour.cmd -Simulation
.\cloud\mettre-a-jour.cmd -Simulation -ApiModifieeSimulation -CaddyModifieSimulation
.\cloud\mettre-a-jour.cmd -Simulation -MediaMTXModifieSimulation -AccepterCoupure
.\cloud\supprimer.cmd -Simulation
.\cloud\supprimer.cmd -Simulation -ClusterAbsentSimulation
```

Trois scénarios supplémentaires doivent s’arrêter avec le code 1. Vérifiez successivement le rappel de suppression après un échec de création, le blocage d’un remplacement de relais avec trois diffusions actives et la suspension du nettoyage quand l’état contient encore des ressources.

```powershell
.\cloud\demarrer.cmd -Simulation -EchecApplySimulation
.\cloud\mettre-a-jour.cmd -Simulation -MediaMTXModifieSimulation
.\cloud\supprimer.cmd -Simulation -StateNonVideSimulation
```

Le [script de contrôle](../scripts/test-kapsule-offline.ps1) propose plusieurs niveaux. Pour exécuter ses vérifications hors ligne sans Docker, sélectionnez `Simulation`.

```powershell
.\scripts\test-kapsule-offline.ps1 -Check Simulation
```

| Option de `-Check` | Contrôle |
| --- | --- |
| `Simulation` | Scénarios de mise à jour et de lancement, préfixes, retrait des Secrets, examen du script injecté et des règles Caddy. Sans Docker. Le [test de restauration TLS](REPRENDRE-LE-PROJET.md#contrôles-hors-ligne-et-hors-cluster) se lance séparément. |
| `Manifests` | Validation kubeconform des manifestes et validation par Caddy de trois configurations. |
| `Helm` | Rendu des deux charts et contrôle des paramètres et des schémas disponibles. Relevez les ressources ignorées. |
| `MediaMTX` | Présence du compteur de débit sur un relais local temporaire. |
| `Terraform` | Formatage, validation et tests simulés. Le cache Linux du fournisseur Scaleway 2.89.0 doit être présent dans `infra-kapsule/.terraform/providers`. |
| `All` | Ensemble des contrôles ci-dessus. |

Les contrôles autres que `Simulation` utilisent Docker sans état Terraform ni kubeconfig. Ils peuvent nécessiter le téléchargement d’images, de charts et de schémas publics.
Pour le bilan des essais réellement exécutés, consultez l’[état du projet](AVANCEMENT.md).
