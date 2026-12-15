# Commande web, OBS et lecteur mobile ou ordinateur

Pour observer un ami sur le site de la séance, suivre le [guide enseignant](INSTALLATION-PROF.md). Le [guide local](TEST-LOCAL.md) décrit le parcours avec Docker sous Windows.

Pour vérifier le parcours web → agent → OBS → MediaMTX sans connexion à Riot, suivre [le test de diffusion avec une fenêtre dédiée](TEST-DIFFUSION.md).

## Ce qui est prêt

Les pages 7 et 8 du PDF sont implémentées : le serveur retrouve la partie, crée une session et son QR code, puis transmet à l'agent le Game ID, la clé spectateur et l'adresse WHIP. L'agent lance LoL, attend que la LCU signale un mode spectateur en cours puis configure et démarre OBS.

**Plusieurs postes peuvent diffuser en parallèle.** Chaque agent peut avoir une seule observation active, de la réservation à la fin de l’arrêt (`Queued`, `Starting`, `Streaming`, `Stopping`). Chaque session a son propre lien et son QR. Les lecteurs d’un même flux partagent la même caméra.

## Mode enseignant en ligne

`--prof` vérifie le poste, le lockfile, le code, `/health` et l’accès authentifié avant de préparer OBS. Le code est conservé sous `%LOCALAPPDATA%\LoLWatch-Prof\acces` avec DPAPI (compte utilisateur). Sous macOS et Linux, le fichier est lisible en clair par le compte, mode `0600` dans un dossier `0700`, respectivement `~/Library/Application Support/LoLWatch/acces` et `$XDG_CONFIG_HOME/lolwatch/acces` (`~/.config` par défaut). Le remplacer avec `--prof --nouveau-code` ou supprimer ce fichier après la séance. Les clés restent dans le processus de l’agent. OBS peut conserver la clé de publication dans son profil pendant le direct. Vérifier son effacement après toute interruption.

Le parcours interactif est aussi accessible avec `--server URL --watch`. Il crée la session, ouvre `/s/{id}`, puis surveille la touche **S** pendant que l’agent continue de traiter les missions. L’agent envoie le même GUID aléatoire au format `D` dans `X-LoLWatch-Agent` sur toutes ses routes authentifiées. Cet identifiant distingue les postes partageant la clé agent. Le lanceur réserve sa session dès la création. Seul l’agent titulaire reçoit les ordres d’arrêt et peut rendre compte du résultat. L’administration conserve son droit de demander l’arrêt.

Sur Mac, le lockfile par défaut est `/Applications/League of Legends.app/Contents/LoL/lockfile`. L’option `--lockfile CHEMIN` est prioritaire. Pour l’arrêt Watch sous macOS ou Linux, l’agent recherche dans `ps` un processus unique du jeu lancé depuis la demande, enfant du client et portant l’argument spectateur complet. Il confirme l’état LCU et l’identité avant `SIGTERM`, attend la sortie puis la confirmation LCU. En cas de doute, quitter depuis le jeu. Riot ne distribue pas LoL pour Linux.

## 1. Préparer une scène OBS dédiée

Pour l’observation d’un ami, activer le serveur WebSocket avec authentification, puis laisser l’agent créer ou sélectionner le profil, la collection et la scène `LoL Watch`. Sur Mac, autoriser l’enregistrement de l’écran pour OBS. L’agent cible une fenêtre unique, coupe les entrées globales de cette collection et laisse le profil et la collection sélectionnés après arrêt. Le test sans jeu emploie la collection courante.

Pour préparer une scène manuellement avec les options `--obs-*` ou une fenêtre de test, procéder ainsi.

1. Dans OBS, créer un **profil** nommé exactement `LoL Watch`, puis le sélectionner.
2. Créer une **scène** nommée exactement `LoL Watch`.
3. Ajouter une source **Capture de jeu**, choisir la capture d'une fenêtre spécifique et sélectionner la fenêtre du jeu League of Legends une fois qu'elle existe. La fenêtre du lanceur Riot n'est pas celle du jeu.
4. Quand la partie s'affiche, vérifier visuellement que la source capture uniquement le jeu. Ajuster la source à l'écran avec Transformer → Ajuster à l'écran.
5. Dans **Outils → Paramètres du serveur WebSocket**, activer le serveur sur le port `4455`, conserver l'authentification et définir un mot de passe. Ne pas ouvrir ce port sur Internet : l'agent utilise uniquement `127.0.0.1`.

L'agent applique 1280 × 720, 30 images/s et un débit vidéo de 4000 kbit/s dans ce profil dédié. Il sélectionne la scène et la destination WHIP. Le nom de scène peut être remplacé par `OBS_SCENE` ; le profil reste `LoL Watch`.

Sur le client testé, le lancement `/watch/launch` laisse le gameflow principal à `None` et signale la lecture par `/lol-gameflow/v1/watch = WatchInProgress`. L'agent tient compte de ce second état pour détecter le démarrage, empêcher un second lancement et surveiller la fin. La vraie partie et sa capture OBS ont été validées. `/spectate/quit` renvoie HTTP 404 pour ce mode sur ce client ; cette commande reste utilisée pour le mode spectateur natif.

Pour arrêter une lecture Watch, l'agent Windows identifie uniquement le processus qu'il a lancé : chemin de `Game/League of Legends.exe` dérivé du lockfile, premier argument spectateur complet (serveur, clé, Game ID et plateforme), date de création postérieure à sa demande et processus parent correspondant au client LCU. Windows CIM fournit les identifiants et dates ; le chemin est lu avec `QueryFullProcessImageName` et les droits minimaux. Si Windows masque la ligne de commande, l'agent recoupe un unique en-tête de journal spectateur créé dans les 30 secondes suivant ce processus, dans le dossier `Logs/GameLogs` de cette installation. Un journal absent, ancien, ambigu ou ne correspondant pas à la partie ne permet aucun arrêt. Les arguments et secrets restent en mémoire et ne sont jamais journalisés par l'agent.

Il faut le même client LCU qu'au lancement et un gameflow principal à l'accueil ou au salon. L'agent demande d'abord la fermeture de la fenêtre ; après deux secondes, si elle reste ouverte, il revalide l'identité et l'état du client avant de terminer ce seul processus, sans ses descendants. Le handle Windows reste ouvert pour identifier le processus d'origine ; les droits demandés se limitent à l'identification, l'attente et la terminaison, sans lecture de la mémoire du jeu. La sortie du processus et le retour LCU sont attendus avant de confirmer la réussite.

Si le client ou l'agent a redémarré, si les droits de lecture des métadonnées sont insuffisants, si plusieurs processus correspondent ou si l'état du client est incertain, l'arrêt est refusé avec un message explicite. Quitter alors l'observation depuis le jeu. Ne pas lancer l'agent en administrateur pour contourner ce refus. Le mode de test sans Riot ne ferme aucun jeu. Le 6 novembre 2026, le contrôleur corrigé a fermé une vraie observation sur le PC : processus spectateur arrêté, état Watch revenu à None et client LoL conservé. L'utilisateur a ensuite confirmé une nouvelle observation suivie d'un arrêt réussi avec l'option 3 dans la même instance de l'agent. Les contrôles d'appartenance et les refus sont aussi testés automatiquement. Refaire le cycle avec le nouvel agent depuis le bouton web Arrêter pour valider l'ensemble de la commande distante.

Tester la connexion sans lancer de partie ni de streaming :

```powershell
.\agent.cmd --obs-diagnostic
```

Le diagnostic lit le port et le mot de passe dans la configuration WebSocket locale d’OBS. La variable `OBS_PASSWORD` permet de remplacer le mot de passe.

Pour un test manuel de publication :

```powershell
.\agent.cmd --obs-start http://127.0.0.1:8889/test/whip
.\agent.cmd --obs-stop
```

Ces commandes modifient la destination de diffusion du profil dédié. Elles refusent de remplacer un streaming déjà actif. Avec le MediaMTX sécurisé de Compose, fournir également `MEDIAMTX_PUBLISH_TOKEN` dans l'environnement ; le conteneur de test initial n'utilise pas encore cette authentification.

## 2. Démarrer le serveur web local

```powershell
.\web.cmd
```

Le script demande quatre secrets, sans les enregistrer :

| Variable | Usage |
| --- | --- |
| `RIOT_API_KEY` | Appels Riot depuis le backend |
| `ADMIN_TOKEN` | Connexion au poste de commande web |
| `AGENT_TOKEN` | Authentification de l'agent Windows |
| `MEDIAMTX_PUBLISH_TOKEN` | Autorisation de publier la vidéo |

Choisir trois clés d'accès différentes, d'au moins 16 caractères, avec lettres ASCII, chiffres, tirets ou underscores. Les conserver dans un gestionnaire de mots de passe pour pouvoir saisir les mêmes valeurs lors des connexions. Ne pas les coller dans une commande enregistrée dans l'historique.

Le script demande ensuite l'adresse du relais accessible au téléphone, au format `http://IP_DU_PC:8889`, avec l'IPv4 actuelle du poste. Une adresse utilisée au campus ou lors d'un essai précédent peut être devenue incorrecte. Le serveur lancé par `web.cmd` seul écoute uniquement sur localhost ; pour commander aussi depuis le téléphone sur le LAN, utiliser `web.cmd -ListenAddress 0.0.0.0` sur le réseau prévu pour le test. Ouvrir **http://127.0.0.1:5080** sur le PC, puis se connecter avec `ADMIN_TOKEN`.

## 3. Connecter l'agent

Dans un deuxième terminal :

```powershell
.\agent.cmd --server http://127.0.0.1:5080
```

Saisir les mêmes clés d’agent et de publication. L’agent lit le port et le mot de passe WebSocket dans la configuration locale d’OBS (`OBS_PASSWORD` reste prioritaire), démarre OBS si nécessaire et interroge le site toutes les deux secondes. Le serveur recherche la partie avec sa propre clé Riot.

Une seule instance de ce mode peut être ouverte par compte utilisateur sur chaque poste. Ctrl+C déconnecte l’agent et laisse le jeu et le flux ouverts. Utiliser **S** ou **Arrêter** avant de quitter. Une nouvelle instance ne reprend pas les missions de la précédente.

### Postes connectés

Le poste qui exécute LoL et OBS reçoit les commandes. Dans les trois modes `--prof`, `--server URL --watch` et `--server URL`, il prépare automatiquement [l’API du jeu et les sauvegardes de configuration](INSTALLATION-PROF.md#piloter-la-caméra). La détection reste possible si les fichiers sont en lecture seule. Le menu local sans serveur conserve son fonctionnement.

Après le premier échange de missions, l’agent signale sa présence environ toutes les dix secondes, y compris pendant le chargement du spectateur. Le serveur détermine le mode invité ou titulaire d’après la clé authentifiée. Il retire le poste de la liste au bout de 30 secondes sans signal ou à l’expiration de la clé invitée si elle survient plus tôt. Le délai de grâce reste disponible pour arrêter la diffusion.

Le libellé **Poste a7c2** reprend les quatre premiers caractères de l’identifiant aléatoire du lancement. Un invité apparaît comme **Poste a7c2 (invité)**. Le signal de présence exclut le nom de la machine, le compte local et le Riot ID. La liste est réservée à l’administration.

| Indicateur | Interprétation |
| --- | --- |
| Libre ou occupé | Une réservation, un démarrage, une diffusion ou un arrêt en cours occupe le poste. |
| LoL | Le client est prêt pour une nouvelle observation à l’accueil ou au salon. La phase est affichée en français. |
| OBS | Avant le départ, l’agent vérifie le profil et la disponibilité. Pendant la diffusion, il vérifie que la sortie est active et a envoyé des octets. |
| Caméra | La détection se fait pendant l’observation. L’absence de caméra à l’accueil est normale. |

## 4. Lancer une session

Depuis l’administration, saisir `Pseudo#TAG` et choisir **Observer**. Le champ facultatif **Poste** s’applique aussi à **Tester la diffusion**. Sans poste connecté, les deux boutons sont désactivés et le site indique « Aucun poste connecté. Ouvre le lanceur sur un PC avec LoL et OBS. »

- **Premier poste libre** conserve la file commune. Le premier poste libre qui réclame une mission reçoit la plus ancienne demande non attribuée. Si tous les postes sont occupés, la demande attend.
- **Un poste précis** réserve la mission à ce seul poste. Un choix déjà hors ligne ou occupé au moment de la vérification initiale est refusé. Si le poste disparaît ensuite, la carte signale sa déconnexion et la demande reste en file. Pour changer de poste, annuler avec **Arrêter**, puis recréer la demande. Un lanceur redémarré reçoit un nouvel identifiant.

Avec `--prof` et `--watch`, le panneau **Session lancée depuis le site** prend la place de l’invite pendant une observation demandée depuis l’administration. Une saisie interrompue est conservée. **S** demande l’arrêt de la session du poste. Sans invite, utiliser **Arrêter** dans l’administration.

La liste affiche toutes les sessions actives. Pour chaque observation, suivre son état et utiliser son propre bouton **Arrêter**. L’[essai à deux postes](DEPLOIEMENT-KUBERNETES.md#essai-à-deux-postes) permet de vérifier que l’arrêt de l’une laisse l’autre en cours.

```text
En attente → Démarrage → Diffusion → Arrêt demandé → Terminée
                           ↘ Échec si une opération échoue
```

Si LoL reste sur l'écran des champions puis annonce un échec de téléchargement spectateur, consulter [le diagnostic du chargement intermittent](DEPANNAGE.md#chargement-spectateur-intermittent). L'acceptation du lancement et l'envoi d'octets par OBS ne garantissent pas que les données de la partie sont déjà affichées. Aucune relance automatique du jeu n'est effectuée.

Le QR ouvre le lecteur en sourdine. Utiliser **Activer le son** pour écouter le jeu. Le lien **Ouvrir le lecteur** sur téléphone ou ordinateur attend un clic sur **Se connecter**. **Vidéo directe** donne accès au relais.

Fermer seulement le lecteur permet de rouvrir le même lien tant que le flux reste actif. Après Arrêter, la session est terminée : aucune vidéo n'est enregistrée par ce service, et une nouvelle diffusion crée un autre lien et un autre QR code.

Une fois la diffusion active, scanner le QR code et vérifier l'image, le son et la reconnexion sur téléphone. Le bouton Arrêter demande à l'agent d'arrêter sa diffusion OBS puis son observation. En cas d'arrêt refusé ou non confirmé, la session affiche un échec et l'observation doit être vérifiée manuellement ; la fermeture du jeu n'est pas annoncée comme réussie. Si OBS a changé de destination entre-temps, l'agent refuse de couper cet autre flux.

Pour vérifier le correctif sans serveur web, relancer `agent.cmd`, utiliser l'option 2 pour ouvrir une observation puis, dans la même instance de l'agent, l'option 3. Attendre la fermeture du jeu et le retour du client à l'accueil. Une deuxième demande d'arrêt doit indiquer qu'aucune observation n'est active. Refaire ensuite le parcours web : nouvelle session, diffusion, Arrêter, puis vérifier OBS arrêté, fenêtre du spectateur fermée, client LoL conservé et session Terminée. Ne pas redémarrer l'agent entre le lancement et l'arrêt : son appartenance au processus est volontairement gardée en mémoire.

## 5. Installer la PWA

La PWA possède un manifeste, des icônes 192/512 et un service worker. Son interface peut s'ouvrir hors ligne, mais une vidéo en direct nécessite le réseau. Aucune réponse API, clé d'accès ou vidéo n'est mise en cache.

Sur le téléphone, l'installation nécessite une adresse **HTTPS**. Le lecteur HTTP en réseau local reste utilisable dans le navigateur ; l'installation sera à tester après le déploiement HTTPS.

- Android : menu du navigateur → Installer l'application, selon le navigateur.
- iOS : Safari → Partager → Sur l'écran d'accueil.

## Docker Compose

`compose.yaml` démarre le web et MediaMTX. `compose.https.yaml` ajoute Caddy pour HTTPS. Ce composant supplémentaire protège les deux conteneurs demandés par le PDF.

Quand MediaMTX sert seul la page de lecture, définir `PLAYER_PUBLIC_URL` avec l’origine du site accessible au téléphone, par exemple `http://192.168.1.20:5080`. L’installateur local et la variante HTTPS la définissent automatiquement. Le QR ouvre alors `/player.html?session={id}&qr=1` sur ce site et démarre la vidéo si elle est en diffusion. Les URL WHIP et WHEP restent celles du relais. Pour une installation manuelle en HTTPS, autoriser aussi l’origine exacte du site dans les origines WebRTC de MediaMTX. Sans ce réglage du QR, le code conserve l’adresse du relais, qui sert déjà le lecteur sur Kapsule.

Pour un démarrage local conteneurisé, copier `.env.example` vers `.env`, remplacer les valeurs et lancer :

```powershell
docker compose up --build -d
```

Le conteneur de test initial `lol-mediamtx` utilise déjà les ports vidéo. L'arrêter avec `docker stop lol-mediamtx` avant de démarrer le nouveau relais ; cette opération ne supprime pas ses données.

Les ports web sont liés à localhost par défaut. Pour le LAN, adapter explicitement `WEB_BIND`, `MEDIA_BIND` et `PUBLIC_IP`. Ne pas publier l'administration en HTTP sur Internet. Les liens publics de lecture sont non répertoriés : toute personne possédant un lien peut regarder le flux, ce ne sont pas des vidéos privées.

## Contrats API

| Route | Autorisation | Rôle |
| --- | --- | --- |
| `GET /health` | publique | État du serveur |
| `GET /api/admin/agents` | Bearer administrateur | Postes vivants, libellé, mode, occupation, identifiant de session et indicateurs LoL, OBS et caméra |
| `GET /api/admin/sessions` | Bearer administrateur | 50 dernières sessions et toute session active plus ancienne, avec `agentId` et dernier résultat `camera` |
| `POST /api/admin/sessions` | Bearer administrateur | `{requestId, player, agentId?}`, création idempotente avec poste facultatif |
| `POST /api/admin/test-sessions` | Bearer administrateur | `{requestId, agentId?}` en mode test uniquement |
| `POST /api/admin/sessions/{id}/stop` | Bearer administrateur | Arrêt d'une session |
| `GET /api/agent/health` | Bearer agent + GUID | HTTP 204 sans retirer de mission |
| `POST /api/agent/presence` | Bearer agent + GUID | `{phase, obsReady, cameraAvailable}` avec phase LCU connue ou nulle, réponse 204 |
| `POST /api/agent/sessions` | Bearer agent + GUID | `{requestId, player}`, réservation idempotente pour cet agent. HTTP 409 en mode test ou pour une nouvelle demande si cet agent est occupé |
| `POST /api/agent/sessions/{id}/stop` | Bearer agent + GUID | Arrêt par l’agent attribué |
| `POST /api/agent/claim` | Bearer agent + GUID | Une mission accessible à cet agent, ou HTTP 204 |
| `POST /api/agent/sessions/{id}/result` | Bearer agent + GUID | Résultat idempotent `{action, success, message}` |
| `POST /api/agent/sessions/{id}/camera/next` | Agent attribué, code permanent ou invité valide + GUID | Retire la plus ancienne commande encore valable (200), ou 204 si aucune |
| `POST /api/agent/sessions/{id}/camera/result` | Agent attribué, code permanent ou invité valide + GUID | Publie `{available, message, players}` et répond 204 |
| `GET /s/{id}` | lien non répertorié | Joueur, état, QR, liens de lecture et caméra |
| `GET /api/public/sessions/{id}` | lien non répertorié | État, adresse de lecture et dernier résultat `camera` dès sa publication, sans clé spectateur |
| `POST /api/public/sessions/{id}/camera` | lien non répertorié, sans code | Enregistre une commande uniquement pour cette session en diffusion (202) |
| `GET /api/public/sessions/{id}/qr.svg` | lien non répertorié | QR vers le lecteur du site ou la page du relais |
| `POST /api/media/auth` | clé de publication dans le protocole MediaMTX | Autoriser publication/lecture |

### Caméra partagée

Dans l’administration, déplier **Caméra** sur la carte de la session en diffusion. Le panneau reste ouvert au rafraîchissement et n’agit que sur sa session. La page du QR, chaque carte et le lecteur utilisent le même module statique `/camera.js`. Les commandes publiques ne transmettent aucune clé d’administration.

Sur ordinateur, les boutons se placent à droite de la vidéo sur grand écran et dessous sur une fenêtre étroite. Hors saisie, **H** ouvre l’aide des [raccourcis caméra](INSTALLATION-PROF.md#piloter-la-caméra). La touche **S** reste réservée au lanceur. La barre d’espace active normalement un bouton qui a le focus.

Toute personne qui a ce lien peut piloter la caméra. Sur le domaine vidéo de Kapsule, le lecteur ouvert par `/session-<32 hex>` rétablit les tirets du GUID. Caddy permet uniquement le GET public de cette session et le POST public de commande sous `/api`. Le lecteur `/player.html?session={id}` du site utilise les mêmes routes. Le lecteur MediaMTX de secours avec barre oblique finale conserve ses commandes vidéo habituelles.

Envoyer du JSON UTF-8 de 1 024 octets au maximum. Pour suivre un joueur, envoyer `{"action":"follow","player":6}` (premier rouge, les bleus occupent les positions 1 à 5 et les rouges 6 à 10). Les autres commandes prennent uniquement le champ `action`, par exemple `{"action":"pause"}`. Les valeurs admises sont `mode`, `attach`, `pause`, `back`, `forward`, `faster`, `slower`, `interface`, `scoreboard`, `minimap`, `healthbars` et `fog`. Une commande invalide ou trop grande donne 400. Une session absente ou hors de l’état `Streaming` donne 409.

Le site accepte au plus quatre commandes par seconde glissante par session, en plus de la limite publique de 120 requêtes par minute par IP sur chaque instance. Au-delà, il renvoie 429. Les trois commandes les plus récentes restent en attente au maximum dix secondes chacune. Le code 202 confirme la mise en file. Le jeu peut encore refuser l’action.

Pendant la diffusion, l’agent interroge `camera/next` au plus une fois par seconde, même en mode `--server URL` sans invite. Une seule commande du jeu peut être en cours entre le clavier et le site. **S** reste prioritaire. La détection reprend automatiquement après dix secondes si le jeu tarde à répondre. Un test sans jeu ne publie aucun résultat artificiel. Seul le poste attribué peut retirer une commande ou publier un résultat. Le délai de grâce après expiration du code invité ne donne aucun droit sur les routes caméra.

Le lecteur actualise l’état toutes les trois secondes. Avant la première publication, le champ `camera` est absent. Le bloc reste masqué si le résultat est absent ou si `available` vaut `false`. Le message public est limité à 80 caractères imprimables. L’agent extrait uniquement `championName` de `playerlist` pour les boutons, jusqu’à dix noms de 48 caractères. Une case vide conserve la position d’un champion inconnu. Si tous sont inconnus, `players` vaut `null`.

## Limites opérationnelles

La présence est enregistrée séparément dans `<SESSIONS_FILE>.agents.json` sur une instance unique, ou dans `lol_agents` sous PostgreSQL. La colonne `lol_sessions.targeted` conserve le choix initial lors d’un rejeu de la même demande. La migration additive s’applique à l’ouverture du stockage. Un ancien lanceur qui ne signale pas sa présence reste invisible dans l’administration. Mettre à jour aussi les lanceurs des postes.

Les missions de lancement et d’arrêt sont délivrées une seule fois. Les résultats peuvent être retentés. En cas de panne pendant une commande, vérifier le poste. Une session en échec n’est pas relancée automatiquement. Après redémarrage du serveur avec stockage fichier, les sessions non terminées passent en échec. Sur Kapsule, PostgreSQL conserve les sessions et leur attribution entre pods, et la clé spectateur jusqu’à la remise de la mission.

Après un échec, une nouvelle session active sur le même agent empêche de demander l’arrêt de l’ancienne. Les autres agents peuvent continuer à diffuser. Si la session en échec n’a jamais été attribuée, le bouton **Arrêter** permet de la clôturer sans envoyer de commande.

Sur la VM, les clés spectateur restent en mémoire. Le fichier JSON contient les identifiants, Riot ID, adresses et états. La file caméra, les heures d’acceptation récentes et le dernier résultat font partie de la session sur la VM comme dans PostgreSQL (colonne `camera` de type `jsonb`). Ces données caméra sont effacées dès la demande d’arrêt, à la fin de la partie ou en cas d’échec. L’historique ancien est purgé à la création de nouvelles sessions après 24 heures. Sauvegarder le volume `sessions` pour le conserver. Le stockage fichier et son verrou conviennent à une seule instance web.

Le parcours web → agent → OBS → MediaMTX a été vérifié sur le PC avec une fenêtre de test et un lecteur Chrome au format mobile : vidéo 1280 × 720 décodée, signal audio reçu et arrêt confirmé par OBS. L'utilisateur a également confirmé le QR, la vidéo, le son et l'arrêt sur son téléphone physique en mode test. Le parcours avec une vraie partie LoL, piloté depuis le web, a ensuite été confirmé jusqu'à la lecture sur téléphone par QR code. L'arrêt Windows ciblé du mode Watch, le retour LCU et l'option 3 du menu ont été vérifiés sur de vraies observations ; le parcours complet du bouton web Arrêter doit être rejoué avec l'agent mis à jour. Les 118 tests .NET ont réussi le 6 novembre 2026 en Debug. Les tests unitaires et API utilisent des réponses simulées pour les dépendances externes ; les essais vidéo distincts utilisent le vrai OBS et le vrai relais.
