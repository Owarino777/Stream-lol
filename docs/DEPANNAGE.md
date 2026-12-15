# Diagnostiquer un incident

[Retour au README](../README.md) · [État des validations](AVANCEMENT.md) · [Journal des séances](JOURNAL-DES-SEANCES.md)

Repérez la dernière étape réussie. Une recherche peut aboutir sans que le client ouvre le jeu. Une diffusion peut aussi démarrer avant que la carte apparaisse. Vérifiez le poste avant de redemander une observation.

## Vérifications rapides

Sur Windows, ouvrez PowerShell à la racine du projet. Utilisez la première commande pour le client LoL et la seconde pour OBS ouvert. Elles ne démarrent aucune diffusion.

```powershell
.\dev\agent.cmd --diagnostic
.\dev\agent.cmd --obs-diagnostic
```

| Symptôme | Action |
| --- | --- |
| `Lockfile absent` ou connexion LCU impossible | Ouvrez LoL jusqu’à l’accueil avec le même compte système. Vérifiez le [chemin du fichier et le diagnostic](WEB-ET-OBS.md#diagnostiquer-lol-et-utiliser-le-menu-local). La LCU est l’interface locale du client LoL. |
| Commande LCU indisponible | Vérifiez la version du client et les [routes utilisées par l’agent](WEB-ET-OBS.md#échanges-avec-riot-et-le-client-lol). |
| Clé Riot refusée | Vérifiez la clé sur le [portail Riot](https://developer.riotgames.com/). Une réponse 401 ou 403 ne suffit pas à prouver son expiration. Dans le menu local, remplacez la clé en mémoire avec **5**. Pour une session web, c’est la clé du serveur qui compte. |
| Quota Riot atteint | Après une réponse 429, le client affiche le délai si l’en-tête `Retry-After` indique un nombre de secondes. Respectez ce délai et évitez les recherches répétées. |
| Aucune partie active accessible | Vérifiez le Riot ID complet, la région Europe de l’Ouest (EUW) et la partie en cours. Une réponse 404 ne distingue pas toutes les causes possibles. |
| Clé spectateur absente | Vérifiez l’amitié acceptée sur le poste de diffusion et la disponibilité de la partie. Les [deux clés de la partie](#observation-depuis-le-patch-1624) doivent être présentes. |
| Code invité ou lanceur bloqué | Suivez le [dépannage du lanceur](INSTALLATION-PROF.md#dépannage). Un code invité ne permet pas de se connecter à l’administration. |
| Serveur indisponible dans l’agent | Gardez le site et l’agent actifs en même temps. Vérifiez la bonne adresse. Sur `/api/agent/claim`, une réponse 204 indique une attente normale. |
| Poste absent ou réservé | Consultez les [règles d’attribution](WEB-ET-OBS.md#postes-connectés). Si le lanceur a redémarré, annulez la réservation en attente et choisissez le nouveau poste. |
| Mot de passe OBS refusé | Vérifiez **Outils → Paramètres du serveur WebSocket**. Activez le serveur et son authentification. Ce mot de passe est distinct des trois jetons du site. |
| OBS utilise déjà une sortie | Arrêtez la diffusion précédente, l’enregistrement, le tampon de relecture ou la caméra virtuelle. Relancez ensuite la préparation du poste. |
| Caméra absente | Vérifiez qu’une partie réelle est en diffusion. Attendez la prochaine détection et consultez les [réglages du jeu](INSTALLATION-PROF.md#réglages-modifiés-sur-le-poste). Certaines commandes peuvent manquer en direct. |

## Image ou son absent

| Symptôme | Action |
| --- | --- |
| Aperçu du jeu noir dans OBS | Gardez la vraie fenêtre du jeu visible. Essayez le mode **Sans bordure**. Sous Windows, vérifiez `League of Legends.exe`. Sur Mac, vérifiez l’autorisation d’enregistrer l’écran. |
| Horloge figée ou noire | Gardez la [fenêtre de test](TEST-DIFFUSION.md#choisir-la-fenêtre-capturée) visible dans une fenêtre séparée. Une fenêtre réduite ou entièrement recouverte peut cesser de s’actualiser. Pour une source manuelle, réinitialisez sa transformation puis ajustez-la à l’écran. |
| Aucune vidéo sur `/test` | Utilisez le QR ou le lien de la session **en diffusion**. Le chemin fixe ne correspond pas aux sessions du site. Un démarrage manuel d’OBS peut conserver une ancienne destination. |
| Téléphone bloqué en local | Vérifiez le même réseau privé, le pare-feu, les ports et l’adresse réseau annoncée au relais. Sur le téléphone, `localhost` désigne le téléphone. Après un changement de Wi-Fi, [redémarrez les services locaux](TEST-LOCAL.md). |
| Échec de lecture sur Internet | Essayez **Ouvrir le lecteur MediaMTX**, puis un autre réseau autorisé. Un filtrage du réseau peut bloquer le transport vidéo ou les services Riot. |
| Vidéo sans son | Vérifiez d’abord le niveau audio de la capture dans OBS. Sous Windows, la capture du son par application nécessite une source compatible. Dans le lecteur, utilisez **Activer le son** ou les commandes de la vidéo. |
| Vidéo inaccessible après l’arrêt | Créez une nouvelle session. Le service ne conserve aucun enregistrement. |

Sur un réseau de campus, une requête de diagnostic a été redirigée vers une page Meraki « Website blocked », catégorie Games. Ce constat est limité à ce réseau. Si un filtrage est annoncé, consultez le responsable du réseau.

## Observation depuis le patch 16.24

Pour une observation, le compte LoL du poste de diffusion doit avoir le joueur dans sa liste d’amis. Attendez environ trois minutes de partie avant la demande. Ce délai ne garantit pas la disponibilité.

Le 14 décembre 2026, un lancement avec les trois arguments historiques a produit ces messages.

```text
ReplaySpectatorDataSource: grid spectating requires -SpectatorKey and -TargetPuuid (key missing, puuid missing).
Replay grid connection failed
```

Le téléchargement est resté bloqué à « Fetch MetaData Phase » lorsque la clé de chiffrement Riot a été réutilisée pour `-SpectatorKey`. Les deux sources ont des rôles distincts.

- L’API Riot fournit `observers.encryptionKey` pour le premier argument du lancement.
- La liste d’amis du client, obtenue par `GET /lol-chat/v1/friends`, fournit `lol.spectatorKey` pour `-SpectatorKey` et `puuid` pour `-TargetPuuid`.

L’agent cherche la correspondance du pseudo et du tag. Si l’ami est introuvable ou si les données requises manquent, il refuse le lancement. Vérifiez le compte connecté sur le poste choisi avant de refaire une recherche.

## Chargement spectateur intermittent

**Symptôme.** L’écran des champions apparaît puis le jeu indique « Chargement des données spectateur impossible. Le jeu va s’arrêter. »

1. Fermez le message. Vérifiez qu’aucune fenêtre du jeu n’est bloquée et que le client est revenu à l’accueil. Le choix **4** du menu local affiche son état.
2. Sur le site, contrôlez OBS et arrêtez la session concernée si nécessaire. Gardez le même agent ouvert. Si l’état du poste est incertain, quittez le spectateur manuellement avant de relancer l’agent.
3. Si l’ami est toujours en partie, refaites une recherche explicite avec le même Riot ID. L’agent ne relance pas le jeu automatiquement.
4. Si l’échec se répète, arrêtez les tentatives. Relevez l’heure, le message exact et les étapes atteintes. Si possible, comparez avec une observation lancée depuis le client LoL.

**Origine de ce diagnostic.** Le 6 novembre 2026, les journaux de 15 h 16 min 18 s et 15 h 18 min 26 s portaient sur deux joueurs de la même partie. La partie, le serveur et la clé spectateur étaient identiques. Les informations initiales étaient reçues dans les deux cas. La première tentative a échoué pendant le téléchargement des blocs vers 110 secondes. La deuxième a affiché la partie vers 55 secondes. La clé a été comparée uniquement en mémoire.

Le problème observé précédait la capture OBS et le transport vidéo. Les journaux ne départagent pas une préparation différée des données, un délai du système spectateur ou une erreur transitoire. Les [notes historiques du patch 14.1](https://www.leagueoflegends.com/en-us/news/game-updates/patch-14-1-notes/) évoquent un délai sans expliquer cet incident. Changer de pseudo n’est pas une solution établie.

## Arrêt refusé ou non confirmé

Conservez le même agent entre le démarrage et l’arrêt. Fermer le lecteur ou déconnecter l’agent ne termine pas le flux. Si l’arrêt échoue, vérifiez la destination active dans OBS. Arrêtez manuellement votre diffusion si nécessaire, puis quittez le spectateur dans le jeu.

Lors d’un essai Windows, le client signalait une lecture `WatchInProgress` tandis que `/spectate` restait à `false`. La commande d’arrêt du spectateur natif renvoyait 404. Windows masquait aussi le chemin et la ligne de commande du processus dans les informations système. L’agent peut donc refuser l’arrêt s’il ne retrouve pas un unique processus correspondant.

Un redémarrage du client ou de l’agent, un changement d’activité ou des métadonnées insuffisantes empêchent la [fermeture ciblée](WEB-ET-OBS.md#arrêt-du-spectateur). Ne désactivez pas les protections du poste. Ne fermez pas tous les processus portant le nom du jeu.

## Signaler le problème

Indiquez la date, l’heure, les versions de LoL et d’OBS, le mode utilisé et le type de réseau. Signalez tout redémarrage de l’agent. Précisez la dernière étape réussie parmi la recherche, l’ouverture du jeu, l’affichage de la carte, l’aperçu OBS, la lecture et l’arrêt.

Les journaux de LoL se trouvent sous `Logs/GameLogs` dans son dossier d’installation. Leurs en-têtes peuvent contenir des arguments secrets. Extrayez uniquement les événements utiles et masquez les identifiants. Ne transmettez aucun journal brut, fichier `lockfile`, PUUID, mot de passe, clé, code invité, jeton, QR ou lien de session.
