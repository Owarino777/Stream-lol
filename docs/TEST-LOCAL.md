# Tester LoL Watch sur un seul PC Windows

[Retour au README](../README.md) · [Guide de reprise](REPRENDRE-LE-PROJET.md) · [État des validations](AVANCEMENT.md)

L’installateur lance le site et le relais vidéo MediaMTX sur le PC. L’agent y commande OBS Studio et, pour une partie réelle, League of Legends. Aucun compte cloud ni code invité n’est nécessaire. Commencez par une horloge et une tonalité pour isoler les problèmes vidéo.

## Installer une fois

1. Préparez Windows 10 ou 11 x64 et PowerShell 64 bits. Démarrez [Docker Desktop](https://www.docker.com/products/docker-desktop/) avec son moteur Linux et Compose 2.24.4 ou plus récent.
2. Installez le [SDK .NET 10.0.403 x64](https://dotnet.microsoft.com/fr-fr/download/dotnet/10.0) et [OBS Studio 30 ou plus récent](https://obsproject.com/fr/download). L’installateur cherche `.tools\dotnet\dotnet.exe` ou `dotnet.exe` dans le chemin système. Le SDK isolé dans un sous-dossier de version par le lanceur invité ne suffit pas à lui seul.
3. Connectez le PC à un réseau privé de confiance avec une adresse IPv4 privée et une passerelle. Utilisez le même réseau pour le téléphone si vous en avez un. Le site local utilise HTTP. Gardez l’administration sur le PC et ne publiez aucun port sur Internet.
4. Extrayez tout le dépôt. Dans le dossier [installer](../installer), double-cliquez sur **`1-Installer.cmd`** avec votre compte habituel. Si le chemin du fichier d’accès `lockfile` est demandé, indiquez celui de LoL ou appuyez sur Entrée pour tester sans jeu.
5. Vérifiez le bilan. L’installation construit le site et l’agent. Elle crée trois jetons chiffrés pour ce compte Windows. Internet sert aux téléchargements puis aux services Riot pour une vraie partie.
6. Pour regarder sur téléphone, autorisez si nécessaire la demande administrateur du pare-feu. Les règles ouvrent les ports TCP 5080, 8889 et 8189 et UDP 8189 sur le profil **Privé**, uniquement pour le sous-réseau local. Si vous refusez, vous pouvez relancer l’installation plus tard.

Smart App Control peut bloquer l’agent compilé localement (`0x800711C7`). L’installateur laisse ce réglage intact. En cas de blocage, vérifiez la provenance du projet et utilisez un poste autorisé.

## Démarrer sans jeu

1. Laissez LoL fermé. Ouvrez OBS et terminez l’assistant. Dans **Outils → Paramètres du serveur WebSocket**, activez le serveur de commande locale avec authentification et mot de passe. Conservez le port local 4455 par défaut.
2. Arrêtez toutes les sorties OBS. Dans une collection de test distincte, par exemple `LoL Watch Test`, créez une scène nommée exactement `LoL Watch`. Désactivez toute capture du bureau, le microphone et les sources inutiles.
3. Dans `installer`, double-cliquez sur **`2-Demarrer.cmd`** et choisissez **2**. Aucune clé Riot n’est demandée.
4. Attendez la confirmation du site et du relais. Gardez la nouvelle fenêtre de l’agent ouverte. L’agent lit le mot de passe dans la configuration locale d’OBS et prépare le profil `LoL Watch`.
5. Revenez dans la fenêtre de démarrage. Appuyez sur **C** quand la copie est proposée. Sur le PC, collez le jeton dans **Clé d’accès administrateur** puis cliquez sur **Se connecter**. Refusez la sauvegarde par le navigateur. La copie est effacée après 60 secondes si elle est encore présente.
6. Sur le site, ouvrez la fenêtre de test. [Configurez sa capture dans OBS et contrôlez la diffusion](TEST-DIFFUSION.md#choisir-la-fenêtre-capturée). L’horloge doit avancer dans le lecteur et la tonalité retentir chaque seconde.
7. [Arrêtez la session et les services](#arrêter-la-session-et-les-services) avant de changer de mode.

## Observer un ami

1. Connectez-vous dans [League of Legends](https://www.leagueoflegends.com/fr-fr/download/) jusqu’à l’accueil. Depuis le patch 16.24, le joueur doit être un ami du compte connecté et être en partie en Europe de l’Ouest (EUW). Attendez environ trois minutes après le début du match.
2. Gardez l’horloge dans sa collection de test. L’agent sélectionne une collection `LoL Watch` distincte pour le jeu. Il prépare sa propre capture et peut [modifier les réglages de caméra](INSTALLATION-PROF.md#réglages-modifiés-sur-le-poste).
3. Relancez **`2-Demarrer.cmd`**, choisissez **1** et collez dans la saisie masquée une clé de développement du [portail Riot](https://developer.riotgames.com/). Sa durée de validité est de 24 heures.
4. Attendez la fenêtre de l’agent. Copiez le jeton avec **C** dans la fenêtre de démarrage et reconnectez-vous au site sur le PC.
5. Dans **Postes connectés**, repérez votre poste. Saisissez le Riot ID complet `Pseudo#TAG` et cliquez sur **Observer**.
6. Vérifiez la carte dans l’aperçu OBS. À l’état **Diffusion en cours**, cliquez sur **Ouvrir le lecteur** puis sur **Se connecter**, ou scannez le nouveau QR sur téléphone. Utilisez les commandes de la vidéo pour activer le son.
7. Vérifiez l’image et le son. Si le jeu l’autorise, [essayez la caméra](INSTALLATION-PROF.md#piloter-la-caméra). Toute personne qui possède le lien peut agir sur le même cadrage.

## Arrêter la session et les services

1. Cliquez sur **Arrêter** dans la carte de la session sur le site. Attendez **Terminée**. Fermer le lecteur ne suffit pas.
2. Vérifiez qu’OBS ne diffuse plus. Pour une vraie partie, vérifiez aussi la fermeture du spectateur et le retour à l’accueil du client LoL.
3. Lancez **`3-Arreter.cmd`** et confirmez avec Entrée si demandé. Ce script arrête l’agent identifié, le site et le relais. Il laisse OBS et le jeu ouverts.
4. Pour refaire un test sans LoL, resélectionnez la collection de test dans OBS.

Docker conserve les variables des conteneurs jusqu’à leur suppression. Après une interruption, vérifiez aussi dans le profil OBS `LoL Watch` que le jeton de publication WHIP a été effacé. WHIP est le protocole utilisé par OBS pour envoyer la vidéo au relais.

## En cas de blocage

- **Site inaccessible** — Vérifiez Docker Desktop et les ports. Après un changement de réseau, arrêtez et redémarrez les services pour recalculer l’adresse annoncée au téléphone.
- **Téléphone bloqué** — Évitez les réseaux invités qui isolent les appareils. Vérifiez le profil Privé, le pare-feu et le QR de la session active.
- **Agent déjà ouvert** — Arrêtez sa session avant de relancer les services. Une seule instance connectée au site est admise par compte sur le PC.
- **OBS, LoL ou arrêt en échec** — Consultez le [diagnostic détaillé](DEPANNAGE.md).

## Désinstaller

Cette action supprime les sessions locales, l’image web locale, les règles créées par l’installation, `installer\.build` et `%LOCALAPPDATA%\LoLWatch`. Elle conserve OBS, LoL, Docker Desktop et les réglages du jeu.

Après l’arrêt, laissez Docker Desktop démarré. Lancez **`4-Desinstaller.cmd`**. Tapez **OUI** et acceptez la demande administrateur si des règles de pare-feu doivent être retirées.
