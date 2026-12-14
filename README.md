# LoL Watch Mobile

LoL Watch recherche la partie active d’un ami EUW, l’ouvre en spectateur sur macOS ou Windows et diffuse l’image et le son vers un téléphone.

**Une observation par poste, six en parallèle par défaut sur le site.** Chaque lanceur réserve sa session. L’administration affiche le nombre de places occupées avec une jauge et présente chaque observation sur une carte avec son état et son QR. Les demandes en attente et les arrêts non confirmés comptent dans le plafond. `MAX_ACTIVE_SESSIONS` accepte un entier de 1 à 50 dans Compose ou via `configure-k8s.ps1 -MaxSessions 6` sur Kapsule.

**État au 14 décembre 2026.** Le 4 décembre, l'enseignant a validé la lecture sur téléphone via la VM Scaleway puis via Kubernetes Kapsule. Lors de la [séance Kapsule du 14 décembre](docs/DEPLOIEMENT-KUBERNETES.md#séance-du-14-décembre-2026), trois publications OBS ont atteint le relais. Le parcours avec un ami a fonctionné ensuite en local sous Windows. **Le nouveau lanceur et la lecture sur iPhone via Kapsule restent à valider en séance.**

Sur Kapsule, le second plan Terraform a donné `No changes`. Les 6 ressources ont été détruites et `state list` était vide. Les ressources de la VM et de la variante Serverless ont aussi été supprimées.

- [État du projet et critères de validation](docs/AVANCEMENT.md)
- [Historique des changements](CHANGELOG.md)
- [Incidents connus et dépannage](docs/DEPANNAGE.md)
- [Commande web, OBS et PWA](docs/WEB-ET-OBS.md)
- [Faire tester le projet par l'enseignant (Windows, macOS)](docs/INSTALLATION-PROF.md)
- [Tester la diffusion sans Riot](docs/TEST-DIFFUSION.md)
- [Déploiement de la VM Scaleway DEV1-M avec Terraform](docs/DEPLOIEMENT-SCALEWAY.md)
- [Déploiement Kubernetes sur Scaleway Kapsule](docs/DEPLOIEMENT-KUBERNETES.md)
- [Déploiement Scaleway Serverless (variante secondaire)](docs/DEPLOIEMENT-SERVERLESS.md)

| Étape des supports de cours | État |
| --- | --- |
| OBS → MediaMTX → téléphone | Validé par l'utilisateur |
| Recherche Riot d'une partie active | Validée avec une vraie partie EUW |
| Lancement et arrêt du spectateur | Partie affichée et capturée lors des essais précédents. Arrêt ciblé confirmé avec l'option 3. Observation d'un ami à retester. |
| Commande web et pilotage OBS | Diffusion et arrêt de bout en bout validés sur la VM avec le bouton **Arrêter** |
| Sessions, liens dynamiques et QR | Lecture sur téléphone validée le 4 décembre sur la VM et sur Kapsule. |
| Installation de la PWA | Manifeste, icônes et service worker présents ; installation HTTPS à tester |
| VM Terraform et Compose (« Infra 2 - Scaleway », pages 11 à 18) | TP réalisé le 4 décembre. HTTPS valide, QR lu en réseau mobile, second plan `No changes`, 3 ressources détruites et état Terraform vide |
| Variante Serverless | Essayée le 1er décembre, déployée et testée le 4 pour le site et l'agent. Pas de vidéo faute de port 8189. Second plan `No changes`, puis suppression |
| Kubernetes (« infra 3 - K8S », pages 19 à 23) | Le 4 décembre, Kapsule 1.37.2, HTTPS par Caddy et PostgreSQL managé privé. Session retrouvée après suppression du pod de l'API en pleine diffusion. Le 14 décembre, déploiement en 1.37.4 avec un worker DEV1-M `Ready`. |
| [Kubernetes, page 24](docs/DEPLOIEMENT-KUBERNETES.md#un-relais-par-worker-page-24) | Relais découvert par l'API. Trois publications OBS (H264 + Opus) via Caddy vers MediaMTX sur un worker. Lecture sur téléphone et choix entre plusieurs workers à vérifier. |
| [Kubernetes, pages 26 et 27](docs/DEPLOIEMENT-KUBERNETES.md#relevés-du-hpa-le-14-décembre) | Au démarrage de .NET, le HPA de l'API est passé à 6 pods avant la charge k6. 2 883 requêtes, 0 échec, médiane de 719 ms et p95 de 2,2 s. Retour à 1 pod environ 13 min après la charge. |
| [Kubernetes, pages 28 à 40](docs/DEPLOIEMENT-KUBERNETES.md#supervision-et-débit-des-relais) | Préparées et vérifiées hors ligne, à exécuter sur Kapsule. Opérateur Prometheus, [Grafana](k8s/monitoring/dashboard-lol-watch.json), débit par relais, Adapter, HPA vidéo et pool de 1 à 3 workers. |

Les [contrôles hors ligne avec Docker](docs/DEPLOIEMENT-KUBERNETES.md#contrôles-hors-cluster-du-14-décembre) ont réussi le 14 décembre. Sur les 57 ressources du rendu Helm, kubeconform en a validé 56 et ignoré 1 faute de schéma. Les 17 ressources de `k8s/*.yaml` sont valides.

Sur Kapsule, `-WithVideoAutoscaling` confie le nombre de relais au HPA vidéo après installation de la supervision. Sans cette option, le script prévoit un relais par worker. `-TestStreamOnly` permet un essai OBS sans LoL. La [procédure](docs/DEPLOIEMENT-KUBERNETES.md#procédure) détaille les essais, les preuves à conserver et la suppression du cluster.

## Démarrer

**[Organiser une séance Scaleway](docs/DEPLOIEMENT-KUBERNETES.md#séance-en-une-commande)** — Sous Windows, préparer Docker Desktop et `infra-kapsule/terraform.tfvars`, puis lancer `.\demarrer-seance.cmd`. Compter environ 20 minutes. Relire le plan et confirmer par **O**. Transmettre uniquement le code invité. Pour supprimer les ressources facturées, lancer **`.\terminer-seance.cmd`**, confirmer le plan de suppression et vérifier que le state est vide. En cas de démarrage partiel, utiliser la même commande de fin. Les deux lanceurs acceptent `-Simulation` pour une répétition hors ligne.

**[Tester le projet](docs/INSTALLATION-PROF.md)** — Pendant la séance, double-cliquez sur `lol-watch.cmd` sous Windows ou `lol-watch.command` sur Mac. Collez le code invité valable **4 h**, saisissez le Riot ID d’un ami et scannez le QR. **S** arrête l’observation. Après expiration, la diffusion continue et le même lanceur conserve le droit d’arrêt pendant 30 minutes. Sous Linux, `./lol-watch.sh` s’arrête au contrôle de LoL.

Le lanceur propose l’installation locale du SDK **.NET 10.0.403** de `global.json`. Le dossier `.tools/dotnet` est exclu de Git. [Essai local sous Windows avec Docker et Wi-Fi](docs/TEST-LOCAL.md).

## Menu de développement sous Windows

Dans PowerShell, depuis le dossier du projet :

```powershell
.\agent.cmd
```

Le script utilise d'abord le SDK local, puis la commande `dotnet` si aucun SDK local n'existe. Son exécution ne demande pas de modifier la politique d'exécution PowerShell.

### 1. Vérifier le client LoL

Ouvrir **League of Legends** et se connecter jusqu'à l'accueil. Le lanceur Riot seul ne suffit pas.

```powershell
.\agent.cmd --diagnostic
```

Résultat attendu : `LCU joignable. État : Accueil.` Le diagnostic ne demande aucune clé API Riot et ne lance ni n'arrête de partie.

Le chemin par défaut est `C:\Riot Games\League of Legends\lockfile`. Pour une autre installation :

```powershell
.\agent.cmd --diagnostic --lockfile "D:\Riot Games\League of Legends\lockfile"
```

Le fichier est créé par LoL et ne doit pas être fabriqué manuellement. Son port et son mot de passe sont relus à chaque requête pour suivre les redémarrages du client.

### 2. Préparer une clé Riot

Se connecter au [portail développeur Riot](https://developer.riotgames.com/) et obtenir une clé de développement. Ces clés expirent après 24 heures selon la [documentation Riot](https://developer.riotgames.com/docs/portal#development-api-keys).

L'agent demande la clé lors de la première recherche, dans une saisie masquée. Coller la clé puis appuyer sur Entrée : aucun caractère ne s'affiche, c'est normal. Échap annule la saisie. La clé reste en mémoire, sans fichier de configuration ni journal sur disque. Ne pas l'envoyer dans une capture ou une conversation, ni partager le `lockfile`.

La variable d'environnement `RIOT_API_KEY` est aussi acceptée, pour un usage automatisé. Éviter de coller une affectation contenant la clé en clair dans un terminal qui enregistre son historique. L'option 5 du menu remplace la clé en mémoire, notamment après son expiration.

### 3. Rechercher puis observer

```powershell
.\agent.cmd
```

| Choix | Action |
| --- | --- |
| 1 | Rechercher la partie active, sans lancer le jeu |
| 2 | Refaire la recherche et demander le lancement de l'observation |
| 3 | Demander l'arrêt du mode spectateur |
| 4 | Afficher l'état du client LoL |
| 5 | Remplacer la clé API Riot en mémoire |
| 0 | Fermer l'agent ; une observation ouverte reste ouverte |

Saisir le **Riot ID complet**, par exemple `Pseudo#EUW`. Choisir un ami en partie sur **EUW**. Le tag n'est pas nécessairement le nom de la région.

Depuis le [patch 16.24](docs/DEPANNAGE.md), l'observation est réservée aux amis. Le 14 décembre, les champs `lol.spectatorKey` et `lol.gameId` ont été observés dans la présence du joueur en partie. Validé le 14 décembre à 16 h 29 : l'agent a lu la clé dans la présence d'un ami en partie (file 2400), lancé le jeu avec `-SpectatorKey` et `-TargetPuuid`, et la carte s'est affichée 8 s plus tard (« Replay connection ready »). À 16 h 42, en local (site et relais dans Docker, téléphone sur le même Wi-Fi), la chaîne complète a fonctionné : session web, agent, observation de l'ami, publication OBS, lecture sur le téléphone.

Une recherche réalise deux appels :

1. `GET https://europe.api.riotgames.com/riot/account/v1/accounts/by-riot-id/{pseudo}/{tag}` pour obtenir le PUUID.
2. `GET https://euw1.api.riotgames.com/lol/spectator/v5/active-games/by-summoner/{puuid}` pour obtenir la partie active.

Les segments d'URL sont encodés. La clé API est envoyée dans l'en-tête `X-Riot-Token`, jamais dans l'URL. La clé spectateur n'est pas affichée. Sans cette clé, la recherche peut réussir mais le lancement est refusé.

Le choix 2 utilise le contrat fourni dans le PDF :

```text
POST https://127.0.0.1:PORT/lol-gameflow/v1/watch/launch

[
  "spectator spectator.euw1.lol.pvp.net:8080 CLE GAME_ID EUW1",
  "-UseRads",
  "-GameBaseDir=.."
]
```

Le programme ne demande un lancement que dans les phases `None` (accueil) ou `Lobby` (salon). Les autres phases, y compris une phase inconnue, sont refusées. Une nouvelle demande pendant une observation en cours n'en déclenche donc pas une seconde si la LCU signale bien l'état occupé.

Le choix 3 distingue deux modes :

- Spectateur natif signalé par `GET /lol-gameflow/v1/spectate` : demande `POST /lol-gameflow/v1/spectate/quit` et attend la confirmation LCU.
- Lecture Watch lancée par cette instance de l'agent : identifie le processus spectateur avec son chemin, son parent LCU, sa date de création et ses arguments. Si Windows masque ces arguments, un unique en-tête de journal récent doit correspondre. L'agent demande la fermeture de la fenêtre, puis termine ce seul processus si nécessaire après nouvelle vérification ; il attend sa sortie et le retour LCU.

Un redémarrage de l'agent ou du client, des métadonnées insuffisantes, une correspondance ambiguë ou un changement d'activité font refuser la fermeture ciblée. Dans ce cas, quitter depuis le jeu. Aucune commande générale d'abandon de partie ni fermeture de tous les processus LoL n'est utilisée. Les détails et la validation réelle sont dans [le guide web/OBS](docs/WEB-ET-OBS.md).

Un retour HTTP positif au lancement signifie que la **demande** a été acceptée par la LCU. Vérifier ensuite que la carte s'affiche. Un [échec intermittent de téléchargement](docs/DEPANNAGE.md#chargement-spectateur-intermittent) a aussi été observé après l'écran des champions. Sa cause reste inconnue. Le succès d'un arrêt n'est annoncé qu'après confirmation.

## Sécurité et limites

- Seules les régions de routage `europe` / `euw1` et la plateforme `EUW1` sont implémentées à cette étape.
- La LCU est locale et [Riot ne garantit pas son support pour les applications tierces](https://developer.riotgames.com/docs/lol#league-client-api). Les routes et les arguments historiques du PDF doivent être validés avec la version installée. Le [schéma extrait de la LCU](https://www.mingweisamuel.com/lcu-schema/lcu/swagger.json) confirme les contrats utilisés, mais peut être ancien.
- La connexion HTTPS Riot vérifie normalement les certificats. La LCU possède un certificat auto-signé : un gestionnaire séparé accepte ce certificat uniquement sur `https://127.0.0.1`, lorsqu'il est présent et dans sa période de validité. Le proxy est désactivé pour cette connexion locale. Cette exception n'est pas appliquée à Riot.
- Les redirections HTTP et les cookies sont désactivés. Chaque appel est limité à 15 secondes et les réponses à 1 Mio.
- Les erreurs n'affichent ni corps distant ni trace technique : ces contenus pourraient inclure des clés. Les secrets ne sont pas ajoutés à un journal.
- Aucun retry automatique des commandes de lancement et d'arrêt. Les comptes rendus de mission peuvent être retransmis sans rejouer la commande. Après un timeout, vérifier le client LoL avant toute nouvelle demande. Une réponse 429 affiche le délai `Retry-After` lorsqu'il est fourni en secondes.
- Le menu traite les actions une par une. Le mode `--server URL` reçoit les missions du web via une connexion sortante authentifiée ; voir le guide web/OBS.

## Organisation

La solution comprend une bibliothèque partagée et deux applications.

```text
src/LoLWatch.Core/           domaine partagé, contrats et client Riot
src/LoLWatch.Agent/          orchestration locale, LCU, OBS, missions et console
src/LoLWatch.Web/            API, sessions, QR et interface web/PWA
tests/LoLWatch.Agent.Tests/  tests .NET, dont les tests PostgreSQL
infra/scaleway/              VM, réseau et démarrage Compose
infra/scaleway-serverless/   variante web sans relais vidéo
infra-kapsule/               cluster, réseau, PostgreSQL, registre et pare-feu
k8s/                         API, MediaMTX, Caddy, HPA, supervision et tableau de bord
scripts/                     configuration et commandes de déploiement et de test
k6/                          scénario de charge de l'API
```

### Choix techniques

L'agent et le serveur web partagent les modèles et le client Riot en C#/.NET 10. Le web utilise QRCoder pour générer localement les QR codes en SVG. Les interfaces permettent de tester sans compte Riot, LoL ou OBS.

Le thème bleu nuit et or utilise les [polices Cinzel et Inter](THIRD-PARTY-NOTICES.md) servies par le site. Sur la page du QR, une pastille colorée accompagne le libellé de l’état de la diffusion.

Le [serveur web](src/LoLWatch.Web/Program.cs) choisit le stockage des sessions au démarrage.

- **Sur la VM**, sans `DATABASE_URL`, l'unique instance web conserve les sessions dans un [fichier JSON](src/LoLWatch.Web/Sessions/FileSessionBackend.cs) remplacé atomiquement. La clé spectateur reste en mémoire.
- **Sur Kubernetes**, `DATABASE_URL` fournit la chaîne de connexion Npgsql à [PostgreSQL](src/LoLWatch.Web/Sessions/PostgresSessionBackend.cs). Plusieurs pods de l'API peuvent ainsi partager les sessions. Une transaction avec verrou consultatif empêche deux pods de livrer la même mission. Le serveur efface la clé spectateur dès la remise de la mission à l'agent.

## Vérifier et compiler

Avec le SDK local :

```powershell
.\.tools\dotnet\dotnet.exe restore LoLWatch.slnx --locked-mode
.\.tools\dotnet\dotnet.exe build LoLWatch.slnx --configuration Release --no-restore
.\.tools\dotnet\dotnet.exe test LoLWatch.slnx --configuration Release --no-restore
.\.tools\dotnet\dotnet.exe format LoLWatch.slnx --verify-no-changes --no-restore
```

Avec un SDK installé globalement, remplacer `.\.tools\dotnet\dotnet.exe` par `dotnet`. Les versions NuGet sont figées dans les fichiers projet et leurs `packages.lock.json` sont à versionner. Les packages xUnit et Microsoft Test SDK servent uniquement aux tests.

Les tests vérifient notamment les entrées invalides, l'encodage des identifiants, les erreurs Riot sans fuite de clé, l'absence de clé spectateur, les états occupés de LoL et l'arrêt exclusivement spectateur. Les contrôles d'appartenance couvrent mauvais jeu, mauvaise clé, processus ancien ou ambigu et redémarrage du client.

Avant le lanceur en ligne, les 154 tests .NET du 14 décembre ont réussi avec `LOLWATCH_TEST_POSTGRES`. Les nouveaux tests du lanceur, de l’attribution et des observations simultanées restent à exécuter. Sans cette variable, les [tests PostgreSQL](tests/LoLWatch.Agent.Tests/PostgresSessionTests.cs) sont ignorés. Utiliser uniquement une base de test jetable, car ces tests suppriment la table `lol_sessions`. Pour la simulation hors ligne du lecteur, lancer `node --test tests/player.test.cjs`.

### Vérifications du parcours réel

| Vérification | Résultat attendu |
| --- | --- |
| Diagnostic, LoL fermé | Message explicite de lockfile absent |
| Diagnostic, LoL ouvert et connecté | État du client affiché |
| Recherche d'un joueur en partie EUW accessible | Identifiant de partie affiché, secrets masqués |
| Observation depuis l'accueil | Demande acceptée puis jeu visible |
| Nouvelle demande sur le même poste pendant une partie ou une observation | Refus sans nouveau lancement |
| [Essai à deux postes](docs/DEPLOIEMENT-KUBERNETES.md#essai-à-deux-postes) à réaliser en séance | Deux QR distincts, deux flux en parallèle, arrêt de l’un sans interrompre l’autre |
| Arrêt de l'observation | Demande acceptée puis fermeture du mode spectateur |
| Arrêt hors mode spectateur | Aucune commande d'arrêt envoyée |

La recherche Riot, l'affichage d'une vraie partie, la capture OBS, la lecture sur téléphone et l'arrêt local ont été confirmés lors des essais précédents sur le poste. Le tableau inclut aussi des cas d'erreur à contrôler lors des mises à jour. Le [suivi des validations](docs/AVANCEMENT.md) détaille les essais en local et dans le cloud.

## Dépannage

| Message | Action |
| --- | --- |
| Lockfile absent | Ouvrir LoL jusqu'à l'accueil ; vérifier le chemin d'installation |
| Clé Riot invalide ou expirée | Renouveler la clé, puis utiliser le choix 5 |
| Aucune partie active accessible | Vérifier le Riot ID, EUW et l'accès à la partie ; une réponse 404 ne permet pas de distinguer toutes les causes |
| Clé spectateur absente | L'observation ne peut pas être lancée à partir de cette réponse Riot |
| Commande LCU indisponible | Vérifier la compatibilité des routes avec la version actuelle du client |
| Connexion LCU impossible | Vérifier que le client est ouvert ; relancer le diagnostic |
| Quota atteint | Respecter le délai indiqué et éviter les recherches répétées |
| Chargement des données spectateur impossible | Vérifier que le joueur est un ami. Pour le [cas intermittent](docs/DEPANNAGE.md#chargement-spectateur-intermittent), fermer l'erreur, vérifier le retour à l'accueil puis refaire une recherche explicite. |
| Processus spectateur non identifié | Ne pas forcer l'arrêt par nom ; vérifier l'installation, le journal récent et l'instance de l'agent, puis quitter manuellement si le refus persiste |

Dans le menu local, le choix 3 concerne uniquement LoL. En mode web, le bouton Arrêter pilote aussi OBS. Voir [le guide web/OBS](docs/WEB-ET-OBS.md).
