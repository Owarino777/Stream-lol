# Tester LoL Watch en local

Le PC héberge le site et le relais vidéo. Connectez le téléphone **au même Wi-Fi privé de confiance**. Gardez l’administration sur le PC. Le site utilise HTTP et toute personne disposant du lien peut regarder le direct.

## Installer une fois

1. Préparez Windows 10 ou 11 x64, [Docker Desktop](https://www.docker.com/products/docker-desktop/) démarré en mode Linux avec Compose 2.24.4 ou plus récent, le [SDK .NET 10.0.403 x64](https://dotnet.microsoft.com/fr-fr/download/dotnet/10.0) et [OBS Studio 30 ou plus récent](https://obsproject.com/fr/download). Internet sert aux téléchargements initiaux et aux services Riot.
2. Clonez le dépôt ou extrayez **tout** le ZIP GitHub. Dans `installer`, double-cliquez sur **`1-Installer.cmd`** avec votre compte habituel. Si le chemin du `lockfile` est demandé, indiquez celui de votre installation LoL ou appuyez sur Entrée pour tester sans jeu.
3. Vérifiez le bilan. L’élévation proposée autorise TCP 5080, 8889 et 8189 et UDP 8189 sur le profil **Privé** et le sous-réseau local. Vous pouvez refuser puis relancer l’installation si le téléphone est bloqué. Les jetons restent chiffrés pour votre compte Windows.

**Smart App Control** peut bloquer l’agent compilé localement (`0x800711C7`). Le lanceur laisse ce réglage intact. Avant toute désactivation dans **Sécurité Windows → Contrôle des applications et du navigateur → Smart App Control**, vérifiez la provenance du code et les consignes du poste. Les versions récentes de Windows 11 permettent la réactivation. Vérifiez que la vôtre le permet et réactivez la protection après l’essai.

## Préparer OBS

- Sans diffusion en cours, créez et sélectionnez un **profil** et une **scène** nommés tous deux `LoL Watch`. L’agent règle le profil sur 720p à 30 images/s et pilote la diffusion.
- Dans **Outils → Paramètres du serveur WebSocket**, activez le serveur sur `4455` avec authentification et mot de passe. Gardez ce port local.
- Ajoutez la source directement dans la scène. Désactivez toute **Capture d’écran**, le micro et les sources inutiles. [Configuration détaillée](WEB-ET-OBS.md#1-préparer-une-scène-obs-dédiée).

## Diffusion de test sans LoL

1. Lancez **`2-Demarrer.cmd`** et choisissez **2**. Aucune clé Riot n’est demandée.
2. Saisissez le mot de passe WebSocket dans la nouvelle fenêtre de l’agent. La saisie est masquée. Gardez cette fenêtre ouverte.
3. Revenez au lanceur et appuyez sur **C**. Sur le site ouvert sur le PC, collez le jeton dans **Clé d’accès administrateur** puis cliquez sur **Se connecter**. Refusez l’enregistrement par le navigateur. La copie est effacée après 60 secondes si elle est toujours présente.
4. Cliquez sur **Ouvrir la fenêtre de test**. Gardez l’horloge dans une fenêtre séparée, visible et non réduite. Dans OBS, ajoutez une **Capture de fenêtre** ciblant exactement **LoL Watch — Fenêtre de test**. Capturez son audio, cliquez sur **Activer le son de test** et vérifiez le vumètre.
5. Cliquez sur **Tester la diffusion**. À l’état **Diffusion en cours**, scannez le QR de la nouvelle session avec le téléphone. Lancez la lecture et activez le son. Vérifiez que l’horloge avance et que la tonalité retentit chaque seconde.
6. Cliquez sur **Arrêter** sur le site. Attendez **Terminée**, vérifiez qu’OBS ne diffuse plus puis lancez **`3-Arreter.cmd`**. Fermer le lecteur seul laisse la diffusion active.

## Partie réelle avec un ami

1. Connectez-vous dans [League of Legends](https://www.leagueoflegends.com/fr-fr/download/) jusqu’à l’accueil. Depuis le patch **16.24**, seul un **ami** est observable. Ajoutez le joueur EUW à vos amis. Attendez environ trois minutes après le début de sa partie. Ce délai est indicatif.
2. Dans OBS, désactivez la capture de test. Ajoutez une **Capture de jeu** active en mode fenêtre spécifique.
3. Relancez **`2-Demarrer.cmd`**, choisissez **1** et saisissez la clé de développement du [portail Riot](https://developer.riotgames.com/) dans le champ masqué. Elle est valable **24 h**. Reconnectez l’agent et le site comme au premier essai.
4. Saisissez le Riot ID `Pseudo#TAG` et cliquez sur **Observer**. Dès que le jeu s’ouvre, sélectionnez **`League of Legends.exe`** dans OBS puis **Transformer → Ajuster à l’écran**. Vérifiez la carte dans l’aperçu et scannez le nouveau QR. Ce parcours avec un ami reste à confirmer depuis le patch 16.24.
5. Cliquez sur **Arrêter**. Vérifiez l’arrêt d’OBS, la fermeture du spectateur et le retour à l’accueil de LoL avant de lancer **`3-Arreter.cmd`**.

## Dépannage

- **Site inaccessible** — Vérifiez Docker Desktop et les ports. Après un changement de Wi-Fi, arrêtez puis redémarrez la pile.
- **Téléphone bloqué** — Évitez le Wi-Fi invité qui isole les appareils. Vérifiez le profil Privé, le pare-feu et le QR de la session active.
- **Agent bloqué** — Pour `0x800711C7`, consultez le paragraphe Smart App Control ci-dessus.
- **OBS inaccessible** — Vérifiez le mot de passe WebSocket, le port 4455 et les deux noms `LoL Watch`.
- **Image noire ou figée** — Gardez l’horloge visible ou sélectionnez la vraie fenêtre du jeu en mode Sans bordure.
- **Observation impossible** — Vérifiez la clé Riot, l’ami EUW en partie et le fichier créé par LoL, par défaut `C:\Riot Games\League of Legends\lockfile`. [Diagnostic détaillé](DEPANNAGE.md).

## Désinstaller

Docker conserve les variables des conteneurs jusqu’à leur suppression. OBS peut enregistrer le jeton WHIP pendant le direct. En cas d’interruption, vérifiez le profil OBS et videz le jeton de publication s’il y figure encore.

Après l’arrêt, laissez Docker Desktop démarré. Lancez **`4-Desinstaller.cmd`**, tapez **OUI** et acceptez l’élévation pour retirer les règles créées. Les sessions, l’image web locale, les binaires et `%LOCALAPPDATA%\LoLWatch` seront supprimés. OBS, LoL et Docker Desktop restent installés.
