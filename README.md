# LoL Watch Mobile

Cette étape correspond aux pages 5 et 6 de `infra.pdf` : rechercher la partie active d'un joueur à partir de son Riot ID, lancer le mode spectateur via le client LoL local et arrêter l'observation sur demande.

La vidéo OBS → MediaMTX → téléphone a été validée en réseau local. Le projet comprend maintenant l'agent Windows, le serveur web, le lecteur mobile installable et la préparation du déploiement Scaleway.

- [Commande web, OBS et PWA](docs/WEB-ET-OBS.md)
- [Tester la diffusion sans Riot](docs/TEST-DIFFUSION.md)
- [Déploiement Scaleway avec Terraform](docs/DEPLOIEMENT-SCALEWAY.md)

| Étape du PDF | État |
| --- | --- |
| OBS → MediaMTX → téléphone | Validé par l'utilisateur |
| Recherche Riot d'une partie active | Validée avec une vraie partie EUW |
| Lancement et arrêt LCU | Partie spectateur réellement affichée et capturée ; arrêt LCU du mode Watch refusé sur le client actuel, sortie manuelle nécessaire |
| Commande web et pilotage OBS | Parcours avec une vraie partie validé jusqu'au téléphone ; limite d'arrêt LCU documentée |
| Sessions, liens dynamiques, QR et PWA | Implémentés ; API et interface testées |
| VM Terraform + Compose | Configuration validée ; déploiement réel à faire |

Les pages 9 et 10 expliquent Terraform avec un exemple Nginx. L'exercice final page 11 est la VM Linux ; Kubernetes reste l'architecture cible du schéma.

## Démarrer

Prérequis : Windows, League of Legends installé et un SDK **.NET 10**. Le SDK 10.0.403 est présent localement dans `.tools/dotnet` sur la machine de développement ; ce dossier n'est pas destiné à Git. Sur une autre machine, installer le SDK depuis [Microsoft](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). La version attendue est définie dans `global.json`.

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

Saisir le **Riot ID complet**, par exemple `Pseudo#EUW`, et choisir un joueur actuellement dans une partie accessible sur **EUW**. Le tag n'est pas nécessairement le nom de la région.

Une recherche réalise deux appels :

1. `GET https://europe.api.riotgames.com/riot/account/v1/accounts/by-riot-id/{pseudo}/{tag}` pour obtenir le PUUID.
2. `GET https://euw1.api.riotgames.com/lol/spectator/v5/active-games/by-summoner/{puuid}` pour obtenir la partie active.

Les segments d'URL sont encodés. La clé API est envoyée dans l'en-tête `X-Riot-Token`, jamais dans l'URL. La clé spectateur n'est pas affichée. Si Riot ne la fournit pas, la recherche peut réussir mais le lancement est refusé.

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

Le choix 3 vérifie `GET /lol-gameflow/v1/spectate`. Il envoie `POST /lol-gameflow/v1/spectate/quit` uniquement lorsque la réponse vaut strictement `true`. Aucun processus n'est tué et aucune commande générale d'abandon de partie n'est utilisée. L'arrêt concerne l'observation signalée par le client local, même si elle a été lancée manuellement.

Un retour HTTP positif signifie que la **demande** a été acceptée par la LCU, pas que le jeu est déjà affiché ou fermé. Vérifier visuellement le résultat ; le mode spectateur peut être différé.

## Sécurité et limites

- Seules les régions de routage `europe` / `euw1` et la plateforme `EUW1` sont implémentées à cette étape.
- La LCU est locale et [Riot ne garantit pas son support pour les applications tierces](https://developer.riotgames.com/docs/lol#league-client-api). Les routes et les arguments historiques du PDF doivent être validés avec la version installée. Le [schéma extrait de la LCU](https://www.mingweisamuel.com/lcu-schema/lcu/swagger.json) confirme les contrats utilisés, mais peut être ancien.
- La connexion HTTPS Riot vérifie normalement les certificats. La LCU possède un certificat auto-signé : un gestionnaire séparé accepte ce certificat uniquement sur `https://127.0.0.1`, lorsqu'il est présent et dans sa période de validité. Le proxy est désactivé pour cette connexion locale. Cette exception n'est pas appliquée à Riot.
- Les redirections HTTP et les cookies sont désactivés. Chaque appel est limité à 15 secondes et les réponses à 1 Mio.
- Les erreurs n'affichent ni corps distant ni trace technique : ces contenus pourraient inclure des clés. Les secrets ne sont pas ajoutés à un journal.
- Aucun retry automatique, en particulier sur les commandes de lancement et d'arrêt. Après un timeout, vérifier le client LoL avant toute nouvelle demande. Une réponse 429 affiche le délai `Retry-After` lorsqu'il est fourni en secondes.
- Le menu traite les actions une par une. Le mode `--server URL` reçoit les missions du web via une connexion sortante authentifiée ; voir le guide web/OBS.

## Organisation

Une petite bibliothèque partagée et deux applications :

```text
src/LoLWatch.Core/   domaine partagé, contrats et client Riot
src/LoLWatch.Agent/  orchestration locale, LCU, OBS, missions et console
src/LoLWatch.Web/    API, sessions, QR et interface web/PWA
tests/LoLWatch.Agent.Tests/
infra/scaleway/      VM, réseau et démarrage Compose
```

Choix : C#/.NET 10 LTS pour partager les modèles et le client Riot. L'agent utilise la bibliothèque standard ; le web ajoute QRCoder pour générer localement les QR SVG (licence MIT, sans service tiers). Les interfaces permettent de tester sans vrai compte Riot, LoL ou OBS. Les sessions sont conservées dans un fichier JSON atomiquement remplacé, adapté à une seule instance web. Aucun Redis, PostgreSQL ou orchestrateur distribué n'est nécessaire pour cette étape.

## Vérifier et compiler

Avec le SDK local :

```powershell
.\.tools\dotnet\dotnet.exe restore LoLWatch.slnx --locked-mode
.\.tools\dotnet\dotnet.exe build LoLWatch.slnx --configuration Release --no-restore
.\.tools\dotnet\dotnet.exe test LoLWatch.slnx --configuration Release --no-restore
.\.tools\dotnet\dotnet.exe format LoLWatch.slnx --verify-no-changes --no-restore
```

Avec un SDK installé globalement, remplacer `.\.tools\dotnet\dotnet.exe` par `dotnet`. Les versions NuGet sont figées dans les fichiers projet et leurs `packages.lock.json` sont à versionner. Les packages xUnit et Microsoft Test SDK servent uniquement aux tests.

Les tests vérifient notamment les entrées invalides, l'encodage des identifiants, les erreurs Riot sans fuite de clé, l'absence de clé spectateur, les états occupés de LoL et l'arrêt exclusivement spectateur. Ils utilisent des réponses HTTP simulées et ne prouvent pas la compatibilité du client LoL installé.

### Parcours réel à valider

| Vérification | Résultat attendu |
| --- | --- |
| Diagnostic, LoL fermé | Message explicite de lockfile absent |
| Diagnostic, LoL ouvert et connecté | État du client affiché |
| Recherche d'un joueur en partie EUW accessible | Identifiant de partie affiché, secrets masqués |
| Observation depuis l'accueil | Demande acceptée puis jeu visible |
| Nouvelle demande pendant une partie/observation | Refus sans nouveau lancement |
| Arrêt de l'observation | Demande acceptée puis fermeture du mode spectateur |
| Arrêt hors mode spectateur | Aucune commande d'arrêt envoyée |

La validation avec une vraie clé Riot et le client LoL demeure nécessaire sur la machine de l'utilisateur.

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

Dans le menu local, le choix 3 concerne uniquement LoL. En mode web, le bouton Arrêter pilote aussi OBS. Voir [le guide web/OBS](docs/WEB-ET-OBS.md).
