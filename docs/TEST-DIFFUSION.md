# Tester la diffusion sans Riot

Dernière mise à jour : 6 novembre 2026. [Avancement](AVANCEMENT.md) · [Dépannage](DEPANNAGE.md) · [Changelog](../CHANGELOG.md).

Ce test utilise le vrai serveur web, le vrai agent Windows, OBS et MediaMTX. Seule l'observation LoL est remplacée par la capture d'une fenêtre de test. Il ne nécessite ni clé Riot ni client LoL ouvert.

## Préparer OBS et le relais

1. Garder Docker Desktop et le relais de développement démarrés. Le conteneur initial s'appelle `lol-mediamtx` ; un autre essai a utilisé `lol-mediamtx-live`. Vérifier le conteneur actif avec `docker ps` et n'utiliser qu'un relais sur les ports 8889/8189. Avec le relais sécurisé de Compose, utiliser la même clé de publication côté web et agent.
2. Dans OBS, sélectionner un **profil** nommé exactement `LoL Watch` et une **scène** nommée exactement `LoL Watch`. Conserver ses autres profils et scènes.
3. Laisser le serveur WebSocket OBS activé sur 4455, avec authentification.
4. Arrêter toute diffusion OBS déjà active avant de commencer.

## Démarrer le serveur de test

Fermer l'ancienne instance de l'agent avec `0`, ou Ctrl+C pour le mode serveur, afin de charger la version modifiée. Depuis la racine du projet :

```powershell
.\web.cmd -TestStreamOnly -ListenAddress 0.0.0.0
```

Le script demande trois clés distinctes d'au moins 16 caractères (lettres, chiffres, tirets ou underscores) : `ADMIN_TOKEN`, `AGENT_TOKEN` et `MEDIAMTX_PUBLISH_TOKEN`. Choisir des clés de développement et conserver leurs valeurs dans son gestionnaire de mots de passe. La saisie est masquée ; aucune clé Riot n'est demandée.

Donner comme adresse du relais `http://IP_DU_PC:8889`, en remplaçant `IP_DU_PC` par l'adresse IPv4 actuelle du PC sur le réseau partagé avec le téléphone. Ne pas utiliser `127.0.0.1` pour le téléphone. Le relais initial a été lancé avec `MTX_WEBRTCADDITIONALHOSTS=10.95.130.145` : si le PC a changé d'adresse, il faut aussi adapter cette annonce WebRTC dans le relais avant de tester le téléphone.

Une adresse connue d'un essai précédent ne doit pas être réutilisée sans vérification. Changer seulement l'adresse saisie dans le web ne modifie pas la configuration du conteneur déjà créé.

Le serveur écoute sur toutes les interfaces pour ce test local. Garder le PC et le téléphone sur le même réseau. Windows doit autoriser le port TCP 5080 pour le web, TCP 8889 pour le lecteur MediaMTX et UDP 8189 pour la vidéo sur ce réseau. Le port OBS 4455 reste local ; ne pas l'ouvrir pour ce test. Le Wi-Fi d'un campus peut isoler les appareils entre eux ; un réseau domestique ou un partage de connexion peut être nécessaire.

## Choisir la fenêtre capturée

1. Sur le PC, ouvrir `http://127.0.0.1:5080/test-source.html` dans une fenêtre de navigateur séparée. Garder cette fenêtre ouverte et non réduite.
2. Dans la scène OBS `LoL Watch`, ajouter une **Capture de fenêtre** et choisir **LoL Watch — Fenêtre de test**. Choisir la correspondance exacte du titre pour éviter de capturer une autre fenêtre si celle-ci est fermée.
3. Désactiver les autres sources visuelles de cette scène, en particulier toute **Capture d'écran**. La capture d'écran est refusée par l'agent.
4. Ajuster la source au cadre. Le profil sera réglé par l'agent sur 1280 × 720, 30 images/s et 4000 kbit/s.
5. Pour le son, activer la capture audio de cette fenêtre dans OBS si disponible, puis cliquer sur **Activer le son de test** dans la fenêtre. Désactiver le microphone et les autres sources audio pour limiter le test à la tonalité. Vérifier le vumètre OBS ; utiliser un casque.

Une fenêtre Chrome réduite ou entièrement recouverte peut cesser d'actualiser l'image capturée. Un onglet différent change aussi le contenu et le titre de la fenêtre. Cette limite a été observée pendant le test : garder l'horloge seule dans une fenêtre dédiée visible. La capture réelle du jeu utilise une autre source et a été testée séparément, en mode Sans bordure sur le poste utilisateur.

## Connecter l'agent puis lancer depuis le téléphone

Dans un deuxième terminal :

```powershell
.\agent.cmd --server http://127.0.0.1:5080
```

Saisir les mêmes clés `AGENT_TOKEN` et `MEDIAMTX_PUBLISH_TOKEN` que côté web. L’agent lit le mot de passe WebSocket dans la configuration d’OBS.

Le mot de passe WebSocket OBS est celui de **Outils → Paramètres du serveur WebSocket** dans OBS, pas l'une des trois clés du serveur web. En cas d'échec, fermer l'agent avec Ctrl+C et vérifier d'abord `agent.cmd --obs-diagnostic`. Après correction, relancer l'agent puis créer une nouvelle session ; ne pas utiliser le lecteur d'une ancienne session en échec. Ne pas cliquer manuellement sur Commencer le streaming : l'agent doit sélectionner la destination de la nouvelle session.

Depuis le téléphone, ouvrir `http://IP_DU_PC:5080`, se connecter avec `ADMIN_TOKEN`, puis cliquer sur **Tester la diffusion**. Le serveur crée une session unique, l'agent démarre OBS, et la session passe de **En attente** à **Diffusion en cours**.

Cliquer sur **Lecteur mobile**, puis **Se connecter** et le bouton Lecture de la vidéo. L'horloge doit avancer et le repère coloré doit se déplacer. Activer le son du lecteur pour entendre la tonalité si elle a été activée et capturée côté OBS.

Ouvrir le lien Lecteur mobile de la session en diffusion, qui contient `?session=...`. La page Lecteur mobile ouverte seule ne choisit aucun flux par défaut ; le chemin historique `/test` n'est pas celui des sessions créées depuis le bouton Tester la diffusion.

Utiliser **Arrêter** sur la page de commande : OBS doit arrêter le streaming et la session passer à **Terminée**. LoL ne reçoit aucune commande pendant ce parcours, y compris lors de l'arrêt et de la surveillance de session.

Fermer uniquement le lecteur du téléphone ne termine pas la session. Le même lien peut être rouvert pendant la diffusion. Après Arrêter, le lien n'est plus un flux actif ; cliquer sur Tester la diffusion crée une nouvelle session et un nouveau QR code.

## Ce que le test prouve

- La commande du téléphone atteint le serveur et l'agent.
- OBS capture et publie réellement vers MediaMTX.
- Le lecteur reçoit une vidéo animée ; le son se vérifie séparément.
- L'arrêt distant termine cette diffusion uniquement.

Le test ne valide ni le chargement des données spectateur Riot ni l'installation de la PWA, qui nécessite HTTPS sur téléphone. Revenir au mode normal avec `web.cmd` sans `-TestStreamOnly` et restaurer une capture du jeu dans OBS avant une observation réelle. Le mode normal conserve la clé Riot obligatoire et n'expose pas la commande de démarrage de test.

Vérification effectuée le 3 novembre 2026 : parcours exécuté avec le vrai agent, OBS 33.0.1 et le conteneur MediaMTX existant. Chrome au format mobile 390 × 844 a reçu une vidéo 1280 × 720 et un signal audio non nul, puis le bouton Arrêter a terminé le flux. Aucun appel LCU n'est nécessaire en mode test ; un test automatisé le vérifie aussi pendant la surveillance et l'arrêt. L'utilisateur a ensuite confirmé sur son téléphone physique le scan du QR code, la vidéo, le son et l'arrêt distant. Le dernier résultat global est de 118 tests .NET réussis en Debug le 6 novembre 2026.

Le profil `LoL Watch` et la collection de scènes `LoL Watch Test` ont été préparés dans OBS pendant cette vérification. Le profil et la collection d'origine ont ensuite été restaurés. Pour refaire le test, sélectionner cette collection et vérifier à nouveau la fenêtre choisie dans la source `LoL Watch Test Window`, car la fenêtre du contrôle automatique a été fermée.
