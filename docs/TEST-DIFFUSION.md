# Tester la diffusion sans Riot

[Retour au README](../README.md) · [Dépannage](DEPANNAGE.md) · [État du projet](AVANCEMENT.md)

L’horloge remplace le jeu. Le site, l’agent, OBS et le relais MediaMTX fonctionnent normalement. Vous pouvez vérifier l’image, le son et l’arrêt à distance sans compte Riot, clé de développement ou partie en cours.

## Choisir le mode de démarrage

- **Premier essai sous Windows** — Suivez le [guide local](TEST-LOCAL.md) jusqu’à la connexion au site en mode **2**. Passez directement à la [préparation de la capture](#choisir-la-fenêtre-capturée).
- **Déploiement Kapsule en mode test** — Suivez la [procédure technique](DEPLOIEMENT-KUBERNETES.md#test-sans-jeu). Utilisez un agent connecté au site sans invite de joueur et lancez la session depuis l’administration.
- **Développement avec un relais déjà configuré** — Suivez la procédure manuelle ci-dessous.

Le mode test et le mode partie réelle s’excluent. Le lanceur avec code invité vérifie la présence de LoL. Pour un essai sans jeu, utilisez l’agent en mode serveur simple. Gardez LoL fermé pour éviter que la préparation de la caméra ne modifie les réglages d’une installation ouverte.

## Démarrer manuellement sous Windows

Ce parcours suppose un relais qui accepte la publication et la lecture des chemins de session. Si le relais délègue ses autorisations au site, il doit joindre **le serveur qui crée les sessions**. Le [relais Compose du dépôt](../deploy/mediamtx.yml) interroge le service `web` interne. Un serveur indépendant lancé sur l’hôte ne le remplace pas automatiquement. Pour partir de zéro, préférez le [parcours local complet](TEST-LOCAL.md).

1. Arrêtez les anciennes sessions et évitez tout conflit de ports. Réservez 5080 au site, 8889 au relais et 8189 en UDP et TCP au transport vidéo sur le réseau privé. Gardez le port de commande OBS local.
2. Ouvrez OBS et activez son serveur WebSocket avec authentification. Arrêtez les sorties en cours. Sélectionnez une collection de test contenant la scène `LoL Watch`.
3. Depuis la racine du dépôt, lancez le site. L’adresse d’écoute ci-dessous couvre toutes les interfaces. Utilisez-la uniquement sur un réseau privé de confiance avec pare-feu adapté.

```powershell
.\dev\web.cmd -TestStreamOnly -ListenAddress 0.0.0.0
```

4. Saisissez les [trois jetons distincts](WEB-ET-OBS.md#démarrer-le-site-et-connecter-un-agent) dans les champs masqués. Aucune clé Riot n’est requise.
5. Pour le relais, saisissez `http://IP:8889`. Remplacez `IP` par l’adresse IPv4 privée actuelle du PC. Vérifiez aussi l’adresse annoncée aux lecteurs par le relais (`MTX_WEBRTCADDITIONALHOSTS`). Changer la saisie du site ne reconfigure pas un relais en cours.
6. Dans un deuxième terminal à la racine, connectez l’agent. Utilisez les mêmes jetons d’agent et de publication que sur le site.

```powershell
.\dev\agent.cmd --server http://localhost:5080
```

7. Ouvrez `http://localhost:5080` sur le PC. Connectez-vous avec le jeton administrateur. Attendez l’apparition du poste. **LoL non prêt** est normal pour ce test.

## Choisir la fenêtre capturée

1. Sur le PC, cliquez sur **Ouvrir la fenêtre de test** depuis l’administration ou ouvrez directement la page `/test-source.html` du site. Placez l’horloge dans une fenêtre de navigateur séparée, visible et non réduite.
2. Dans OBS, vérifiez le profil et la scène `LoL Watch`. Ajoutez directement dans la scène une **Capture de fenêtre** ciblant **LoL Watch — Fenêtre de test**. Exigez la correspondance exacte du titre. Si vous réutilisez une source comme `LoL Watch Test Window`, vérifiez à nouveau sa cible.
3. Désactivez toute capture d’écran et les autres sources visuelles. Utilisez **Transformer → Ajuster à l’écran**. Vérifiez que l’aperçu montre uniquement l’horloge et son repère.
4. Activez la capture audio de cette fenêtre si disponible. Coupez le microphone et les autres entrées. Utilisez un casque. Cliquez sur **Activer le son de test** dans la fenêtre et vérifiez le niveau sonore dans OBS.

Une fenêtre réduite ou entièrement recouverte peut cesser de s’actualiser. Changer d’onglet peut aussi changer la cible. Le repère coloré peut rester fixe si la réduction des animations est activée. Fiez-vous à l’horloge.

## Diffuser, lire et arrêter

1. Cliquez sur **Tester la diffusion** sur le site. Laissez l’agent choisir la nouvelle destination dans OBS. Ne démarrez pas la diffusion manuellement.
2. Attendez **Diffusion en cours**. Sur téléphone, scannez le QR de la session. Sur ordinateur, cliquez sur **Ouvrir le lecteur** puis sur **Se connecter**.
3. Vérifiez que l’horloge avance. Activez le son dans le lecteur. Vous devez entendre une tonalité par seconde. Contrôlez séparément la vidéo et l’audio.
4. Fermez puis rouvrez le lien pendant la diffusion. Le flux doit rester actif. Un lecteur ouvert sans session ne choisit aucune vidéo par défaut. Le chemin fixe `/test` est réservé à une publication manuelle distincte.
5. Cliquez sur **Arrêter** dans l’administration. Vérifiez que la session passe à **Terminée** et qu’OBS cesse de diffuser. Une autre session crée un autre QR.
6. Arrêtez les [services locaux](TEST-LOCAL.md#arrêter-la-session-et-les-services), supprimez le [déploiement Kapsule](DEPLOYER-SUR-SCALEWAY.md#supprimer-le-déploiement) ou fermez vos deux terminaux manuels avec **Ctrl+C** selon votre mode de démarrage. Arrêtez séparément tout relais démarré à la main.

Ce parcours ne lance ni ne ferme le jeu. Il ne vérifie ni le chargement du spectateur, ni les commandes de caméra, ni l’installation du lecteur comme application web. Pour une vraie partie, redémarrez en mode normal avec une clé Riot valide et laissez l’agent préparer la capture du jeu dans sa collection dédiée.
