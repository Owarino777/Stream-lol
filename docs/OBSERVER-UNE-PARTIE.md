# Regarder une partie sur téléphone ou ordinateur

[Retour au README](../README.md) · [État du projet](AVANCEMENT.md)

Le lien du direct et le code invité donnent des accès différents. Choisissez le parcours qui correspond à ce que vous avez reçu.

| Ce que vous avez | Comment commencer |
| --- | --- |
| Un QR ou un lien de lecture pour une partie en cours | Ouvrez-le directement dans le navigateur. Vous n’avez rien à installer. |
| Un code invité et un ordinateur pour diffuser | Suivez la procédure ci-dessous. Le code se colle dans le lanceur, jamais sur le site. |
| Seulement le dépôt | [Relancez le projet sur un seul PC, puis sur Scaleway](REPRENDRE-LE-PROJET.md). |

## Lire la vidéo

1. Attendez **Diffusion en cours** puis scannez le QR. Sur ordinateur, depuis la page du QR, cliquez sur **Ouvrir le lecteur** puis sur **Se connecter**.
2. Appuyez sur **Lecture** si nécessaire. La vidéo démarre sans son. Cliquez sur **Activer le son** ou utilisez les commandes audio intégrées à la vidéo.
3. En cas d’échec, essayez **Ouvrir le lecteur MediaMTX**. Ce lecteur de secours ne propose pas les commandes du jeu.
4. Fermez la page pour quitter la lecture. La diffusion continue sur le poste. Vous pouvez rouvrir le même lien pendant la partie.

Sur Scaleway, utilisez le Wi-Fi ou les données mobiles. En local, restez sur le même réseau privé que le PC.

**Toute personne qui a ce lien peut regarder la partie et piloter la caméra** si le jeu le permet. Partagez-le uniquement avec le groupe concerné. Le QR et le lien ne donnent pas accès à l’arrêt de la diffusion.

## Préparer le poste de diffusion

Le poste est l’ordinateur qui fait tourner le jeu et OBS Studio. Le lanceur démarre l’agent, le programme qui reçoit les demandes du site et commande ces deux applications. Pour ce parcours avec code invité, vous n’avez besoin ni de Docker, ni de clé de développement Riot, ni de droits d’administration sur le site.

- Utilisez Windows 10 ou 11 x64, ou macOS 13 ou plus récent sur Mac Intel ou Apple Silicon. Le lanceur s’arrête si Smart App Control est actif sous Windows. Utilisez un poste autorisé. Sous Linux, le lanceur s’arrête au contrôle du jeu. Vous pouvez y regarder la vidéo dans un navigateur.
- Installez [OBS Studio 30 ou plus récent](https://obsproject.com/fr/download). Ouvrez-le et terminez l’assistant. Dans **Outils → Paramètres du serveur WebSocket**, activez le serveur de commande locale et l’authentification par mot de passe.
- Sur Mac, autorisez OBS dans **Réglages Système → Confidentialité et sécurité → Enregistrement de l’écran**. Relancez OBS après ce changement.
- Arrêtez toute sortie OBS en cours, y compris l’enregistrement, la caméra virtuelle et le tampon de relecture.
- Ouvrez [League of Legends](https://www.leagueoflegends.com/fr-fr/download/) et connectez-vous jusqu’à l’accueil du jeu. Le lanceur Riot seul ne suffit pas.
- Depuis le patch 16.24, ajoutez le joueur à la liste d’amis du compte connecté **sur ce poste**. Attendez qu’il soit en partie sur Europe de l’Ouest (EUW) depuis environ trois minutes. Ce délai est indicatif.

Le lanceur prépare le profil et la collection de scènes `LoL Watch` dans OBS. Il peut aussi [activer les commandes du jeu et sauvegarder les réglages](#réglages-modifiés-sur-le-poste).

## Démarrer et arrêter une observation

1. Extrayez tout le projet dans un dossier où vous pouvez écrire. Double-cliquez sur **`lol-watch.cmd`** sous Windows ou **`lol-watch.command`** sur Mac.
2. Si le kit de développement .NET manque, tapez **O** pour installer la version de [global.json](../global.json) dans le projet. La première préparation peut prendre environ une minute.
3. Collez le code invité dans la saisie masquée puis validez. Aucun caractère ne s’affiche. Le lanceur le conserve pour votre compte et indique l’heure locale d’expiration. Gardez le code confidentiel, y compris dans vos captures d’écran.
4. Gardez cette fenêtre ouverte. Saisissez le Riot ID complet de votre ami, par exemple `Pseudo#TAG`. Le tag n’est pas forcément `EUW`. Validez. Le navigateur ouvre la page du QR.
5. Vérifiez que l’aperçu OBS montre uniquement la carte du jeu. À l’état **Diffusion en cours**, [ouvrez le lecteur](#lire-la-vidéo).
6. Pour terminer, cliquez dans la fenêtre du lanceur et appuyez sur **S**. Attendez **Observation terminée**. Vérifiez l’arrêt d’OBS et la fermeture du spectateur. Saisissez un autre Riot ID ou appuyez sur **Entrée** à vide pour quitter.

**Si l’organisateur démarre depuis le site**, communiquez-lui le libellé affiché, par exemple **Poste a7c2 (invité)**. Laissez l’invite ouverte sans appuyer sur Entrée. Le panneau **Session lancée depuis le site** apparaît quand l’agent reçoit la demande. Utilisez le QR de la carte d’administration. Le [choix du poste](WEB-ET-OBS.md#postes-connectés) détermine quel compte LoL doit avoir le joueur dans ses amis.

Dans les terminaux compatibles, un symbole tourne pendant l’attente et le démarrage. Sur Mac, vous pouvez garder le profil **Basique** de Terminal. Voici les repères du panneau lorsque le jeu accepte les commandes.

```text
Diffusion en cours. Scanne le QR avec ton téléphone.
[S] Appuie sur S pour arrêter l'observation.
[1-0] joueurs  [C] caméra  [H] aide
```

**Expiration du code.** Le code invité vaut quatre heures par défaut à partir de sa création. L’expiration n’arrête pas la diffusion. Gardez le même lanceur ouvert. Vous disposez de 30 minutes supplémentaires pour demander l’arrêt avec **S** ou annuler une demande réservée en attente. Ensuite, si le flux continue, arrêtez-le dans OBS et quittez le spectateur dans LoL. Demandez un nouveau code pour une autre observation. Un remplacement du code par l’organisateur invalide l’ancien pour tout le groupe dès la mise à jour du site.

## Piloter la caméra

Dans le lecteur, utilisez les boutons **Caméra** sous la vidéo ou à droite. Choisissez un champion parmi les **Bleus** et les **Rouges**. Si son nom manque, utilisez sa position dans l’équipe. Les mêmes boutons figurent sur la page du QR et dans le panneau **Caméra** de chaque carte d’administration.

Tous les spectateurs d’une même session voient le même cadrage et le dernier résultat. Envoyez une commande à la fois. Attendez le changement dans la vidéo. La pause du jeu agit sur tout le groupe, celle du lecteur uniquement sur votre écran.

Dans le lanceur interactif, attendez le rappel **[1-0] joueurs  [C] caméra  [H] aide**. Dans le lecteur, quittez le champ d’adresse. Appuyez directement sur les touches, sans valider par Entrée.

| Touche | Action demandée au jeu |
| --- | --- |
| **1 à 5** | Suivre les joueurs bleus dans l’ordre |
| **6, 7, 8, 9, 0** | Suivre les joueurs rouges dans l’ordre |
| **C** | Passer au mode suivant parmi `top`, `focus`, `fps` et `tps` |
| **L** | Détacher ou rattacher la caméra |
| **Espace** | Mettre en pause ou reprendre, sauf sur un bouton sélectionné dans le lecteur |
| **← / →** | Reculer ou avancer de dix secondes |
| **+ / −** | Doubler ou diviser par deux la vitesse, entre ×0,25 et ×8 |
| **I** | Afficher ou masquer l’interface |
| **T** | Afficher ou masquer les scores |
| **M** | Afficher ou masquer la mini-carte |
| **B** | Afficher ou masquer les barres de vie |
| **F** | Activer ou désactiver le brouillard de guerre |
| **H** | Afficher l’aide du lanceur ou ouvrir et fermer celle du lecteur |
| **S** | Demander l’arrêt dans le lanceur uniquement, même pendant l’attente ou le démarrage |

Utilisez le pavé numérique ou la rangée de chiffres AZERTY sans Majuscule. Sous Windows, la touche **6** sélectionne un joueur même si elle porte **−**. Pour ralentir, utilisez **−** du pavé numérique.

En direct, le jeu peut refuser certaines commandes ou ne proposer aucun contrôle. L’agent vérifie de nouveau leur disponibilité environ toutes les dix secondes. Vous pouvez continuer à regarder ou agir dans la fenêtre du jeu. Un test sans partie n’offre aucune commande du jeu.

## Réglages modifiés sur le poste

Au démarrage, l’agent connecté au site tente d’activer l’interface de commande locale du jeu. Dans le dossier `Config` de LoL, il règle `EnableReplayApi=1` dans la section `[General]` de `game.cfg`. Il ajuste aussi `PersistedSettings.json` si la section synchronisée est reconnue. Avant la première modification de chaque fichier, il en conserve une copie portant le suffixe `.lolwatch-sauvegarde`. Si le spectateur est déjà ouvert, rouvrez-le lors de la prochaine observation.

Pour revenir en arrière, fermez le lanceur et LoL. Remettez `EnableReplayApi=0` dans `game.cfg` et la valeur `"0"` dans le réglage synchronisé s’il existe. Vous pouvez aussi restaurer les fichiers sauvegardés. Cela annule les autres modifications effectuées depuis la sauvegarde. Au prochain lancement, l’agent pourra réactiver les commandes.

OBS garde le profil et la collection sélectionnés. Rétablissez les vôtres après la diffusion. Vérifiez aussi l’[effacement des accès enregistrés](WEB-ET-OBS.md#accès-enregistrés), surtout sur un poste partagé.

## Dépannage

- **Code expiré ou refusé** — Le lanceur demande un nouveau code si le serveur signale l’expiration. Vérifiez que le site est accessible. Si le nouveau code correspond à un autre déploiement, vérifiez OBS et LoL avant de rouvrir le lanceur.
- **Réponse incertaine** — Saisissez de nouveau le même Riot ID dans le lanceur pour retrouver la demande.
- **Échec après le démarrage** — Vérifiez OBS et le jeu. Si le lanceur propose de demander l’arrêt après l’échec, saisissez **S** puis **Entrée** à l’invite.
- **Capacité atteinte** — Attendez la libération d’une place. Saisissez à nouveau le Riot ID si votre code reste valide.
- **SDK absent** — Installez le [SDK .NET 10.0.403](https://dotnet.microsoft.com/fr-fr/download/dotnet/10.0) pour votre système, avec le paquet `.pkg` sur Mac.
- **Archive sur Mac** — Si Gatekeeper bloque l’ouverture, vérifiez la provenance du projet et utilisez le clic droit puis **Ouvrir**.
- **Safari sans vidéo** — Touchez **Lecture**. Essayez le lecteur de secours ou changez de réseau pour un direct sur Internet. Scannez de nouveau le QR.
- **Partie introuvable, image noire ou arrêt refusé** — Suivez le [diagnostic par symptôme](DEPANNAGE.md).

Pour remplacer le code enregistré, ouvrez un terminal à la racine du dossier extrait. Sous Windows, utilisez PowerShell.

```powershell
.\lol-watch.cmd -NouveauCode
```

Sur Mac, utilisez Terminal. Vous pouvez aussi omettre l’option pour un démarrage ordinaire.

```bash
bash lol-watch.command --nouveau-code
```

Si les cadres s’affichent mal, activez les caractères simples. Si les couleurs ou les animations gênent, activez le texte ligne par ligne. Choisissez la ou les options utiles avant d’ouvrir le lanceur. Un nouveau terminal rétablit l’affichage habituel.

```powershell
$env:LOLWATCH_ASCII = '1'
$env:NO_COLOR = '1'
.\lol-watch.cmd
```

```bash
LOLWATCH_ASCII=1 NO_COLOR=1 bash lol-watch.sh
```
