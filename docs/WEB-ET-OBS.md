# Commande web, OBS et interface de programmation

[Retour au README](../README.md) · [Architecture et lexique](ARCHITECTURE.md) · [État du projet](AVANCEMENT.md)

Pour une première partie, suivez le [guide du spectateur](OBSERVER-UNE-PARTIE.md). Pour héberger le site et le relais sur un PC Windows, utilisez le [guide local](TEST-LOCAL.md). Cette référence détaille les modes de l’agent et les échanges entre les composants.

## Choisir le mode de l’agent

| Mode | Utilisation | Démarrage et arrêt |
| --- | --- | --- |
| Menu local, sans option | Diagnostiquer LoL, chercher une partie, tester le spectateur sans site ni diffusion | Choix **2** puis **3** dans le même terminal |
| `--invite` | Diffuser avec un code invité via le lanceur Windows ou Mac | Riot ID dans le lanceur ou demande du site, puis **S** ou **Arrêter** |
| `--server URL --watch` | Afficher la même invite avec les jetons d’agent et de publication | Riot ID ou demande du site, puis **S** ou **Arrêter** |
| `--server URL` | Recevoir les missions du site sans invite de joueur, y compris les tests sans LoL | **Observer** ou **Tester la diffusion**, puis **Arrêter** sur le site |

Les trois modes connectés partagent un verrou par compte utilisateur sur le poste. Une seule instance peut recevoir des missions. **Ctrl+C** déconnecte l’agent et peut laisser ouverts le jeu et la diffusion. Terminez toujours la session avant de fermer le terminal.

Les exemples utilisent PowerShell à la racine du dépôt. Les fichiers `.cmd` sont propres à Windows. Les lanceurs de développement `dev\agent.cmd` et `dev\web.cmd` cherchent d’abord `.tools\dotnet\dotnet.exe`, puis la commande `dotnet`. Sur Mac, utilisez le [lanceur invité](OBSERVER-UNE-PARTIE.md) ou le SDK .NET indiqué dans [global.json](../global.json) pour appeler directement le projet de l’agent.

```bash
dotnet run --project src/LoLWatch.Agent -c Release -- --help
```

## Diagnostiquer LoL et utiliser le menu local

1. Ouvrez League of Legends jusqu’à l’accueil avec le même compte système que l’agent.
2. Vérifiez la connexion à la LCU, l’interface locale du client LoL. Le diagnostic ne demande aucune clé Riot et ne lance ni ne ferme de partie.

```powershell
.\dev\agent.cmd --diagnostic
```

À l’accueil, vérifiez que le diagnostic affiche `LCU joignable. État : Accueil.` Le client crée un fichier nommé `lockfile` contenant son port et ses identifiants locaux. Ne le fabriquez pas et ne le partagez pas. L’agent le relit pour obtenir les paramètres de connexion à jour.

| Système | Chemin attendu |
| --- | --- |
| Windows | `C:\Riot Games\League of Legends\lockfile` |
| macOS | `/Applications/League of Legends.app/Contents/LoL/lockfile` |

Pour une autre installation, indiquez le fichier complet. Ajoutez la même option pour utiliser le menu. Le lanceur Windows avec code invité accepte `-Lockfile`.

```powershell
.\dev\agent.cmd --diagnostic --lockfile "D:\Riot Games\League of Legends\lockfile"
.\dev\agent.cmd --lockfile "D:\Riot Games\League of Legends\lockfile"
```

3. Pour une installation standard, ouvrez le menu sans option.

```powershell
.\dev\agent.cmd
```

| Choix | Action |
| --- | --- |
| **1** | Chercher la partie active du joueur sans lancer le jeu |
| **2** | Refaire la recherche et demander le lancement du spectateur |
| **3** | Arrêter l’observation LoL uniquement |
| **4** | Vérifier l’état du client LoL |
| **5** | Remplacer la clé Riot en mémoire |
| **0** | Quitter le menu en laissant une éventuelle observation ouverte |

4. À la première recherche, saisissez le Riot ID `Pseudo#TAG` et une [clé de développement Riot](https://developer.riotgames.com/) valide. La saisie de la clé est masquée. **Échap** l’annule. Le menu garde la clé en mémoire et accepte aussi `RIOT_API_KEY` dans son environnement. Évitez les commandes qui laisseraient la clé dans l’historique.
5. Pour vérifier le cycle complet, utilisez le choix **2** avec un ami EUW en partie. Attendez la carte, puis choisissez **3**. Vérifiez la fermeture du spectateur et le retour à l’accueil. Un second arrêt doit signaler l’absence d’observation.

## Échanges avec Riot et le client LoL

Le menu interroge Riot depuis l’agent. Pour une session web, c’est le serveur qui effectue ces deux requêtes. Les segments sont encodés et la clé de développement est transmise dans l’en-tête `X-Riot-Token`.

```http
GET https://europe.api.riotgames.com/riot/account/v1/accounts/by-riot-id/{pseudo}/{tag}
GET https://euw1.api.riotgames.com/lol/spectator/v5/active-games/by-summoner/{puuid}
```

Le premier appel fournit le PUUID, l’identifiant unique du joueur. Le second fournit les données de partie sur la plateforme `EUW1`. La recherche peut aboutir sans clé de chiffrement utilisable. L’observation exige cette clé et les données de l’ami connecté au jeu.

L’agent vérifie les états `/lol-gameflow/v1/gameflow-phase` et `/lol-gameflow/v1/watch`. Il accepte uniquement l’accueil (`None`) ou le salon (`Lobby`) sans lecture en cours. Une phase occupée ou inconnue empêche le lancement. Il cherche ensuite le pseudo et le tag dans `/lol-chat/v1/friends`. Depuis le patch 16.24, l’agent ajoute deux arguments de lancement aux trois paramètres de base. Il lit la clé spectateur de l’ami (`-SpectatorKey`) et son identifiant (`-TargetPuuid`) dans le client local.

```http
POST /lol-gameflow/v1/watch/launch
Content-Type: application/json

[
  "spectator spectator.euw1.lol.pvp.net:8080 {cleRiotDePartie} {gameId} EUW1",
  "-UseRads",
  "-GameBaseDir=..",
  "-SpectatorKey={cleDePresence}",
  "-TargetPuuid={puuidLocal}"
]
```

Les accolades indiquent les valeurs construites par [ActiveGame](../src/LoLWatch.Core/Domain/ActiveGame.cs). L’agent les transmet à la LCU sans afficher ces arguments. Une réponse positive indique que la demande a été acceptée. Vérifiez ensuite que la carte apparaît.

Pour Riot et la LCU, chaque appel est limité à 15 secondes et chaque réponse à 1 Mio. Les cookies et les redirections sont désactivés. Les erreurs évitent d’afficher les corps de réponse et les traces techniques. Les appels Riot utilisent la vérification HTTPS habituelle. Pour la LCU, un client séparé sans proxy accepte le certificat local sur la boucle IPv4 uniquement, à condition qu’il soit présent et dans sa période de validité.

La [documentation Riot sur le client](https://developer.riotgames.com/docs/lol#league-client-api) et le [schéma communautaire des routes LCU](https://www.mingweisamuel.com/lcu-schema/lcu/swagger.json) servent de repères. Vérifiez toujours les routes avec le client installé. L’agent s’appuie sur [LcuClient](../src/LoLWatch.Agent/Infrastructure/LcuClient.cs).

## Préparer OBS

OBS Studio capture et diffuse la vidéo. Activez le serveur de commande WebSocket avec authentification dans **Outils → Paramètres du serveur WebSocket**. Gardez son port local, 4455 par défaut. Sur Mac, accordez à OBS l’autorisation d’enregistrer l’écran. Fermez les boîtes de dialogue et arrêtez toute sortie active avant le lancement.

En mode connecté, l’agent démarre OBS au besoin. Il lit le port et le mot de passe dans la configuration locale du module WebSocket. La variable `OBS_PASSWORD` peut remplacer le mot de passe pour un lancement direct. L’agent vérifie la version d’OBS et prépare le profil `LoL Watch` en 1280 × 720, à 30 images/s et 4 000 kbit/s, avec les encodeurs x264 et Opus.

Même en mode serveur sans invite, l’agent tente de préparer la caméra dès qu’il accède au fichier `lockfile` de LoL. Vérifiez les [réglages modifiés et leur restauration](OBSERVER-UNE-PARTIE.md#réglages-modifiés-sur-le-poste). Le menu local ne modifie pas ces fichiers.

- **Partie réelle** — L’agent crée ou sélectionne la collection et la scène `LoL Watch`. Les modes interactifs préparent cette collection dès la connexion. Il coupe les entrées audio globales de cette collection et cherche une seule fenêtre du jeu. Désactivez toute source étrangère à l’observation. Vérifiez l’aperçu et le son avant de partager le QR.
- **Test sans jeu** — Utilisez la collection courante avec une scène `LoL Watch`. [Ajoutez et contrôlez la capture de fenêtre](TEST-DIFFUSION.md#choisir-la-fenêtre-capturée). Le test utilise cette source manuelle.
- **Après l’arrêt** — Resélectionnez vos propres profil et collection. OBS conserve la sélection de l’agent. Pour les lancements directs, `OBS_SCENE` permet de changer le nom de scène. Le profil reste `LoL Watch`.

### Diagnostic et publication manuelle

Ouvrez OBS puis contrôlez la connexion sans lancer de partie ni de diffusion.

```powershell
.\dev\agent.cmd --obs-diagnostic
```

Pour une publication manuelle, sélectionnez vous-même le profil `LoL Watch` et préparez la scène du même nom. Ajoutez directement une **Capture de fenêtre** ou une **Capture de jeu** ciblant la fenêtre précise. Ajustez-la à l’écran et désactivez les autres sources. Le relais doit accepter le chemin `/test`. Avec le relais sécurisé de Compose, fournissez `MEDIAMTX_PUBLISH_TOKEN` dans l’environnement de l’agent.

```powershell
.\dev\agent.cmd --obs-start http://localhost:8889/test/whip
```

Cette commande modifie la destination du profil dédié. Le protocole WHIP sert à publier vers le relais. Vérifiez l’envoi puis, **uniquement si le flux actif est toujours le vôtre**, arrêtez cet essai.

```powershell
.\dev\agent.cmd --obs-stop
```

L’arrêt manuel ne vérifie pas la destination. Pour une session web, utilisez **Arrêter** sur sa carte. L’agent compare alors la destination active à celle de la mission avant de couper le flux.

## Démarrer le site et connecter un agent

Depuis la racine du projet, démarrez le serveur web de développement. Préparez séparément un relais MediaMTX compatible, ou utilisez la [pile Compose](#docker-compose) pour lancer les deux services ensemble. N’exécutez pas deux serveurs sur le même port.

```powershell
.\dev\web.cmd
```

Le script lit les variables disponibles ou demande les valeurs manquantes en saisie masquée. Gardez les jetons dans un gestionnaire de mots de passe. Choisissez trois jetons distincts de 16 à 256 caractères parmi les lettres ASCII, les chiffres, le tiret et le tiret bas.

| Variable | Usage |
| --- | --- |
| `RIOT_API_KEY` | Clé Riot pour la recherche de partie, absente en mode test |
| `ADMIN_TOKEN` | Jeton administrateur à saisir sur le site |
| `AGENT_TOKEN` | Jeton de l’agent pour recevoir et rendre les missions |
| `MEDIAMTX_PUBLISH_TOKEN` | Jeton utilisé par OBS pour publier sur le relais |

Indiquez comme `MEDIAMTX_PUBLIC_URL` l’origine du relais accessible au lecteur, par exemple `http://IP:8889`. Remplacez `IP` par l’adresse privée actuelle du PC. Le serveur web écoute par défaut sur la machine locale. Le [test sans Riot](TEST-DIFFUSION.md) détaille les options d’écoute sur le réseau privé.

Dans un deuxième terminal, connectez l’agent au site. Saisissez les mêmes jetons d’agent et de publication. Pour une invite de joueur en mode réel, ajoutez `--watch`.

```powershell
.\dev\agent.cmd --server http://localhost:5080
```

Ouvrez `http://localhost:5080` sur le PC. Collez le jeton administrateur dans **Clé d’accès administrateur** puis cliquez sur **Se connecter**. Refusez son enregistrement et utilisez **Se déconnecter** après l’essai. La déconnexion ne termine aucune observation.

L’agent accepte HTTPS pour le site ou HTTP sur la boucle locale uniquement. La destination WHIP doit se terminer par `/whip`, sans identifiants, paramètres ni fragment. Pour cette destination, HTTP est aussi accepté sur une IPv4 privée.

## Accès enregistrés

Le mode `--invite` vérifie le poste et son `lockfile`. Il vérifie ensuite le site, les droits de l’agent et la publication sur le chemin `test` avant de préparer OBS. Il enregistre le code accepté pour le compte courant. Pour effacer ce code après la dernière diffusion, fermez le lanceur et supprimez uniquement le fichier `acces` correspondant.

| Système | Stockage du code |
| --- | --- |
| Windows | `%LOCALAPPDATA%\LoLWatch-Prof\acces`, chiffré par Windows pour ce compte |
| macOS | `~/Library/Application Support/LoLWatch/acces`, en clair avec accès réservé au compte |
| Linux | `$XDG_CONFIG_HOME/lolwatch/acces` ou `~/.config/lolwatch/acces` par défaut, mêmes restrictions que sur Mac. LoL reste indisponible sur Linux. |

Sur les systèmes Unix, le fichier utilise les droits `0600` et le dossier `0700`. Le code regroupe l’adresse HTTPS du site, un jeton d’agent et un jeton de publication. Le format invité comprend aussi une échéance. Le serveur décide de l’expiration et conserve un [délai pour demander l’arrêt](OBSERVER-UNE-PARTIE.md#démarrer-et-arrêter-une-observation). Le renouvellement du code invité change le jeton d’agent invité. Le jeton de publication possède un cycle de vie distinct.

OBS peut enregistrer le jeton de publication en clair dans `service.json` pendant le direct. L’agent tente de l’effacer à l’arrêt sur le profil dédié. Après une interruption, vérifiez le profil et effacez le jeton s’il y figure encore.

## Postes connectés

Dans l’administration, choisissez **Poste** avant de cliquer sur **Observer** en mode réel ou **Tester la diffusion** en mode test. Le site désactive l’action si aucun poste n’est connecté, si la liste est indisponible ou si le poste choisi n’est plus libre.

- **Premier poste libre** — Le premier agent libre qui réclame une mission reçoit la plus ancienne demande sans attribution. Si tous les postes sont occupés, la demande attend dans la limite de la capacité du site.
- **Poste précis** — Choisissez le libellé communiqué par le diffuseur, par exemple **Poste a7c2 (invité)**. Vérifiez que le compte connecté à LoL sur cet ordinateur a le joueur dans ses amis.
- **Depuis le lanceur** — La saisie du Riot ID réserve la demande à cet agent dès sa création. Le navigateur ouvre la page du QR. Une demande reçue depuis le site affiche **Session lancée depuis le site** et conserve la saisie interrompue.

Le site autorise six sessions actives par défaut. Réglez `MAX_ACTIVE_SESSIONS` de 1 à 50 dans Compose ou utilisez l’option `-MaxSessions` de [configure-k8s.ps1](../scripts/configure-k8s.ps1). Une session en attente, en démarrage, en diffusion ou en cours d’arrêt occupe une place. La jauge compte ces sessions, y compris les demandes non attribuées. Un agent reçoit une seule observation à la fois.

L’agent interroge le site avec une pause de deux secondes entre les cycles. Après le premier échange, il signale sa présence environ toutes les dix secondes, même pendant le chargement du jeu. L’administration actualise les cartes et la liste toutes les quatre secondes. Chaque lancement produit un nouvel identifiant aléatoire. Le libellé en reprend les quatre premiers caractères. La présence ne transmet ni nom de machine, ni compte système, ni Riot ID.

| Indicateur | Interprétation |
| --- | --- |
| Libre ou occupé | Une réservation ou une session active occupe le poste |
| LoL | Le client est disponible pour une observation à l’accueil ou au salon |
| OBS | Avant le départ, l’agent vérifie le profil et l’absence de sortie active. En diffusion, il vérifie que la sortie est active et a envoyé des octets. |
| Caméra | La détection se fait pendant l’observation. Son absence à l’accueil ou lors d’un test est normale. |

Après 30 secondes sans signal ou à l’expiration du code invité, le poste disparaît de la liste. Une demande déjà réservée lui reste affectée. En cas de redémarrage du lanceur, annulez la demande en attente avec **Arrêter**, puis créez-en une pour le nouveau poste.

## Suivre et arrêter la session

| État de la carte | Contrôle à effectuer |
| --- | --- |
| En attente de l’agent | Vérifiez le poste choisi. **Arrêter** annule la demande avant sa remise. |
| Démarrage de la diffusion | Attendez le spectateur et l’aperçu OBS. L’agent vérifie jusqu’à 90 fois l’état du jeu avec une seconde entre les essais. |
| Diffusion en cours | Vérifiez l’image de la carte et le son dans le lecteur. OBS a envoyé des octets, mais le jeu peut encore charger ses données. |
| Arrêt demandé | Gardez le même agent ouvert. L’agent arrête sa publication OBS avant de fermer le spectateur. |
| Terminée | Contrôlez l’arrêt d’OBS et le retour du client LoL à l’accueil. Le service ne conserve aucun enregistrement vidéo. |
| Échec | [Vérifiez le poste](DEPANNAGE.md) avant de créer une autre session. Une nouvelle session active peut empêcher de demander l’arrêt de la précédente. |

Un échec sans agent attribué peut être clôturé depuis la carte. Pour une session échouée déjà attribuée, une nouvelle demande d’arrêt nécessite une place libre. Si l’agent a été fermé, contrôlez manuellement OBS et le jeu. Une nouvelle instance ne reprend pas une ancienne mission.

**Essai à deux postes.** Réservez le premier dans l’administration. Lancez une deuxième observation au clavier de l’autre poste. Vérifiez que chaque QR ouvre le bon flux et que chaque commande caméra reste sur sa session. Appuyez sur **S** dans le premier lanceur. Vérifiez que le second continue de diffuser.

### Arrêt du spectateur

- **Mode natif** — Si `GET /lol-gameflow/v1/spectate` confirme une observation, l’agent demande `POST /lol-gameflow/v1/spectate/quit` puis attend la confirmation du client.
- **Mode Watch** — La lecture peut apparaître comme `WatchInProgress` alors que la phase principale reste à `None` et que `/spectate` vaut `false`. L’agent traite cette lecture comme une observation en cours. Seule l’instance qui l’a lancée peut demander la fermeture ciblée de son processus.

Pour Watch, l’agent exige le même client LoL, une phase principale à l’accueil ou au salon et un processus unique. Il vérifie son chemin dans le dossier `Game`, son parent, sa date de création depuis la demande et le premier argument spectateur complet.

Sous Windows, l’agent lit les métadonnées système et le chemin avec des droits limités. Si la ligne de commande est masquée, il recherche un unique en-tête correspondant dans `Logs/GameLogs`, dans un dossier créé dans les 30 secondes suivant le lancement du processus. Il demande la fermeture de la fenêtre. Après deux secondes, il revérifie l’état du client et l’identité du processus avant une éventuelle terminaison ciblée. Le contrôle conserve une référence au processus d’origine, sans lire la mémoire du jeu.

Sur Mac, l’agent recoupe les informations fournies par `ps` avec l’heure de démarrage du processus. Il vérifie de nouveau le client et le processus avant le signal de fermeture `SIGTERM`. Dans les deux cas, il attend la sortie puis la confirmation de la LCU. En cas de doute, quittez le spectateur depuis le jeu.

## Lecteur et application web

Le [lecteur](../src/LoLWatch.Web/wwwroot/player.js) reçoit la vidéo en temps réel avec WebRTC. Sous HTTPS, il utilise le protocole WHEP pour demander le flux au relais. Sous HTTP ou sans prise en charge suffisante du navigateur, il affiche le lecteur MediaMTX intégré. Les [instructions de lecture](OBSERVER-UNE-PARTIE.md#lire-la-vidéo) expliquent les commandes audio.

Vous pouvez installer le lecteur comme application web progressive (PWA). Sur téléphone, cliquez sur **Ouvrir le lecteur** depuis le site HTTPS. Sur Kapsule, le lecteur ouvert directement sur le domaine vidéo ne propose pas cette installation.

- Sous Android, choisissez **Installer l’application** si le navigateur propose cette option.
- Sous iOS, dans Safari, choisissez **Partager → Sur l’écran d’accueil**.

L’application démarre sur `/player.html` sans session sélectionnée. Saisissez l’adresse **Vidéo directe** de la session active. Le manifeste déclare des icônes de 192 et 512 pixels. Le script de cache hors ligne conserve l’interface du lecteur et ses ressources locales. Il ne met en cache ni réponses de l’API, ni clés, ni vidéos. Le direct nécessite le réseau.

## Docker Compose

[compose.yaml](../compose.yaml) démarre le site et MediaMTX. [compose.https.yaml](../compose.https.yaml) ajoute Caddy devant les deux services pour HTTPS. Pour une installation guidée sur le réseau local, utilisez [l’installateur Windows](TEST-LOCAL.md).

Pour un lancement manuel, libérez d’abord les ports nécessaires. Copiez [.env.example](../.env.example) vers `.env` sans écraser un fichier existant. Remplacez toutes les valeurs factices. Utilisez une clé Riot valide ou activez `TEST_STREAM_ONLY=true` pour un essai sans jeu. Ne versionnez jamais ce fichier.

```powershell
docker compose up --build -d
```

Le site et la signalisation du relais écoutent par défaut sur la boucle locale aux ports 5080 et 8889. **Le port média 8189 est publié en UDP et TCP sur toutes les interfaces** par le fichier de base. Le [complément de l’installateur](../installer/compose.local.yaml) lie ce port à l’adresse privée sélectionnée.

Pour un essai sur le réseau privé, réglez `WEB_BIND`, `MEDIA_BIND`, `PUBLIC_IP` et `MEDIAMTX_PUBLIC_URL`. Gardez aussi le site accessible sur la boucle locale pour l’agent HTTP. L’installateur ajoute cette seconde écoute. Vérifiez le pare-feu et l’annonce du relais après chaque changement de réseau.

Quand le relais héberge uniquement son lecteur standard, définissez `PLAYER_PUBLIC_URL` avec l’origine du site accessible au téléphone, par exemple `http://IP:5080`. Autorisez aussi cette origine dans `MTX_WEBRTCALLOWORIGINS` côté MediaMTX. Le QR ouvre alors `/player.html?session={id}&qr=1` sur le site. Les adresses de publication et de lecture vidéo restent celles du relais. L’installateur et le complément HTTPS préparent ces deux réglages. Sans `PLAYER_PUBLIC_URL`, le QR vise la session sur le relais.

Après avoir arrêté les observations et déconnecté l’agent, arrêtez la pile manuelle lancée avec le fichier de base.

```powershell
docker compose down
```

## Contrats API

Les routes d’administration et d’agent exigent un jeton dans l’en-tête `Authorization` avec le schéma `Bearer`. L’agent joint aussi son identifiant unique dans `X-LoLWatch-Agent` au format GUID avec tirets. Le serveur distingue les agents permanents et invités d’après le jeton. L’identifiant distingue les postes qui partagent le même accès.

Pour chaque création, générez un `requestId` unique. En cas de réponse incertaine, réutilisez-le avec le même joueur et le même choix de poste. La demande répétée retrouve la session existante. Les missions de lancement et d’arrêt ne sont livrées qu’une fois. L’agent peut retransmettre un résultat sans rejouer la commande.

### Administration

| Route | Contrat |
| --- | --- |
| `GET /api/admin/agents` | Postes connectés, identifiant de session, disponibilité, état de LoL, d’OBS et de la caméra |
| `GET /api/admin/sessions` | Les 50 dernières sessions et toutes les sessions actives plus anciennes, avec `agentId` et résultat `camera` |
| `GET /api/admin/sessions?withCapacity=true` | Objet avec `sessions`, `activeSessions` et `maxActiveSessions` |
| `POST /api/admin/sessions` | `{requestId, player, agentId?}` en mode réel, poste facultatif |
| `POST /api/admin/test-sessions` | `{requestId, agentId?}` en mode test uniquement |
| `POST /api/admin/sessions/{id}/stop` | Arrêt ou annulation de la session |

### Agent

| Route | Contrat |
| --- | --- |
| `GET /api/agent/health` | Réponse 204 sans retirer de mission |
| `POST /api/agent/presence` | `{phase, obsReady, cameraAvailable}` avec phase LCU connue ou nulle, réponse 204 |
| `POST /api/agent/sessions` | `{requestId, player}`, réservation pour cet agent. Réponse 409 en mode test ou pour une nouvelle demande si l’agent est occupé |
| `POST /api/agent/sessions/{id}/stop` | Arrêt demandé par l’agent attribué |
| `POST /api/agent/claim` | Une mission accessible à cet agent, ou réponse 204 |
| `POST /api/agent/sessions/{id}/result` | Résultat de mission `{action, success, message}` |
| `POST /api/agent/sessions/{id}/camera/next` | Retrait de la plus ancienne commande encore valable, réponse 200 ou 204 si aucune |
| `POST /api/agent/sessions/{id}/camera/result` | Dernier état `{available, message, players}`, réponse 204 |

Pendant les 30 minutes suivant l’expiration du code, les routes d’arrêt, de retrait de mission et de résultat de mission restent accessibles sous conditions. L’agent peut récupérer un arrêt pour sa session en cours. Il ne peut ni recevoir un nouveau démarrage, ni utiliser les routes caméra avec l’accès expiré.

### Site et relais

| Route | Accès et réponse |
| --- | --- |
| `GET /health` | Public, état du serveur |
| `GET /api/public/config` | Public, relais prêts et mode de test |
| `GET /api/public/load` | Public si `LOAD_TEST_ROUTE=true`. Calcul de charge sans appel Riot. Désactivez-le après la mesure. |
| `GET /s/{id}` | Page non répertoriée avec joueur, état, QR, liens de lecture et caméra |
| `GET /api/public/sessions/{id}` | État, joueur, adresses et dernier résultat `camera` dès sa publication, sans clé spectateur |
| `POST /api/public/sessions/{id}/camera` | Commande sans code, uniquement en diffusion |
| `GET /api/public/sessions/{id}/qr.svg` | QR vers le lecteur du site ou la session du relais |
| `POST /api/media/auth` | Contrôle MediaMTX. Lecture sur `test` ou chemin d’une session en démarrage, en diffusion ou en arrêt. La publication nécessite en plus le jeton de publication. |

### Caméra partagée

L’administration, la page du QR et le lecteur utilisent [camera.js](../src/LoLWatch.Web/wwwroot/camera.js). Chaque carte garde son panneau ouvert ou fermé pendant les actualisations. Le lecteur propose aussi les [raccourcis caméra](OBSERVER-UNE-PARTIE.md#piloter-la-caméra). Toute personne disposant du lien peut envoyer une commande sans jeton administrateur.

Sur le domaine vidéo de Kapsule, Caddy sert le lecteur LoL Watch pour `/session-<32 chiffres hexadécimaux>`. Le lecteur restitue les tirets de l’identifiant. Sous `/api`, Caddy ne transmet que la lecture publique d’une session et l’envoi public d’une commande caméra. Le chemin de session terminé par une barre oblique ouvre le lecteur de secours MediaMTX.

Envoyez un objet JSON UTF-8 de 1 024 octets au maximum. Pour suivre le premier joueur rouge, utilisez la position 6. Les cinq bleus occupent les positions 1 à 5 et les cinq rouges les positions 6 à 10.

```json
{"action":"follow","player":6}
```

Les autres commandes acceptent uniquement le champ `action`. Ses valeurs possibles sont `mode`, `attach`, `pause`, `back`, `forward`, `faster`, `slower`, `interface`, `scoreboard`, `minimap`, `healthbars` et `fog`.

| Réponse | Signification |
| --- | --- |
| 202 | Commande mise en attente. Le jeu peut encore la refuser. |
| 400 | Commande invalide ou limite du corps de commande dépassée |
| 409 | Session absente ou hors diffusion |
| 429 | Quota atteint. Attendez avant de réessayer. |

Le site accepte au plus quatre commandes par seconde glissante et par session. Il applique aussi une limite de 120 envois publics de commandes par minute et par adresse vue par chaque instance. Les trois commandes les plus récentes restent en attente au maximum dix secondes chacune.

Lorsque le jeu est disponible, l’agent attribué demande la commande suivante au plus une fois par seconde. Une seule commande du jeu peut être en cours entre le clavier et le site. **S** reste prioritaire. L’agent réessaie la détection environ toutes les dix secondes. Les tests sans jeu n’envoient aucun résultat de caméra.

Le lecteur actualise l’état environ toutes les trois secondes. Le panneau reste masqué si `camera` est absent ou si `available` vaut `false`. Le message public est limité à 80 caractères imprimables. Pour les boutons, l’agent ne renvoie que les noms des champions, jusqu’à dix libellés de 48 caractères. Une case vide conserve la position d’un champion inconnu. Si tous sont inconnus, `players` vaut `null`.

## Conservation des sessions

Sans `DATABASE_URL`, une instance unique conserve les sessions dans `SESSIONS_FILE`, par défaut `data/sessions.json`, et les présences dans le fichier voisin portant le suffixe `.agents.json`. Le fichier contient les identifiants, Riot ID, adresses et états. Les clés spectateur restent en mémoire. Au redémarrage du site, les sessions actives passent en échec pour éviter la répétition d’une mission. Sauvegardez le volume `sessions` de Compose si vous devez conserver cet historique.

Avec PostgreSQL, les instances partagent `lol_sessions` et `lol_agents`. Une transaction avec verrou consultatif protège les changements de session. La clé spectateur reste en base jusqu’à la remise de la mission. La colonne `targeted` conserve le choix initial du poste et `camera` contient les données de caméra au format `jsonb`. Le serveur ajoute les colonnes manquantes à l’ouverture du stockage. Mettez aussi à jour les lanceurs, car un ancien agent sans signal de présence reste invisible dans l’administration.

Dans les deux modes, la file caméra, les heures d’acceptation récentes et le dernier résultat sont effacés à la demande d’arrêt, à la fin de partie ou en cas d’échec. La création d’une session purge les sessions inactives créées depuis plus de 24 heures.
