# Regarder une partie sur téléphone ou ordinateur

Le site fonctionne **uniquement pendant la séance**. Le téléphone peut utiliser la 4G ou le Wi-Fi. Vous n’avez besoin ni de Docker ni d’un compte administrateur sur le site.

Pour consulter Grafana et Prometheus depuis un ordinateur ou un téléphone, demandez les deux adresses HTTPS au responsable de la séance et les identifiants par un canal privé.

Le **code invité est valable 4 heures par défaut** à partir de sa création par l’organisateur. Gardez-le confidentiel. Collez-le uniquement dans la saisie masquée du lanceur et ne le montrez jamais dans une capture d’écran. Si l’organisateur génère un nouveau code, le précédent cesse de fonctionner pour tout le groupe.

Le site accepte **6 observations simultanées par défaut**, à raison d’une par poste. Chaque personne utilise son lanceur et son propre QR.

## Avant la première partie

- Utilisez **macOS 13 ou plus récent** (Apple Silicon ou Intel) ou **Windows 10/11 x64**. Sous Windows, le lanceur s’arrête si Smart App Control est actif. Sous Linux, le lanceur vérifie les prérequis jusqu’à LoL, que Riot ne propose pas sur ce système.
- Installez [OBS Studio 30 ou plus récent](https://obsproject.com/fr/download). Ouvrez-le une fois, terminez l’assistant et activez le serveur **avec authentification** dans **Outils → Paramètres du serveur WebSocket**. Sur Mac, autorisez OBS dans **Réglages Système → Confidentialité et sécurité → Enregistrement de l’écran**. Quittez toute diffusion en cours.
- Ouvrez [League of Legends](https://www.leagueoflegends.com/fr-fr/download/), connectez-vous et restez à l’accueil. Ajoutez le joueur EUW à vos amis. Depuis le patch 16.24, seuls les amis sont observables. Attendez environ **3 minutes** après le début de la partie.

## À chaque séance

1. Extrayez tout le projet. Double-cliquez sur **`lol-watch.command`** sur Mac ou **`lol-watch.cmd`** sur Windows. Si le SDK .NET manque, tapez **O** pour l’installer dans ce dossier.
2. À la première demande, collez le code reçu et appuyez sur Entrée. Le lanceur le conserve pour votre compte et affiche « Code valable jusqu'à HH:MM » à l’heure locale de votre ordinateur.
3. Gardez le lanceur ouvert. Pour démarrer vous-même, saisissez le Riot ID **`Pseudo#TAG`** et validez. Votre navigateur affiche le QR. Si l’organisateur démarre la partie depuis le site, laissez l’invite ouverte sans appuyer sur Entrée. Le panneau **Session lancée depuis le site** apparaît dès que votre poste prend la demande.
4. Attendez **Diffusion en cours** et vérifiez que l’aperçu OBS montre uniquement le jeu. Scannez le QR du lanceur ou de la carte d’administration. Sur ordinateur, utilisez **Ouvrir le lecteur** puis **Se connecter**. La vidéo démarre sans son. Utilisez **Activer le son** pour écouter la partie.
5. Pour arrêter, appuyez sur **S** dans le lanceur et attendez **Observation terminée**. Saisissez un autre Riot ID ou appuyez sur Entrée pour quitter. Fermer Safari ne coupe pas la diffusion.

**Si le code expire pendant la partie**, la diffusion continue. Gardez le même lanceur ouvert et appuyez sur **S** dans les **30 minutes** qui suivent l’expiration pour arrêter l’observation ou annuler une demande encore en attente. Passé ce délai, si la diffusion continue, arrêtez-la dans OBS et quittez le mode spectateur dans LoL. Pour démarrer une autre observation, il faut un nouveau code, même si le site reste accessible.

## Choisir un poste dans l’administration

Le poste de diffusion est l’ordinateur qui exécute LoL, OBS et le lanceur. Le lanceur affiche un libellé court comme **Poste a7c2**. Communiquez ces quatre caractères à l’organisateur pour qu’il choisisse le bon ordinateur. Le site ajoute **(invité)** pour les codes temporaires.

Dans **Postes connectés**, l’organisateur voit les postes libres ou occupés, la phase de LoL et l’état d’OBS et de la caméra. Il peut garder **Premier poste libre** ou choisir un poste libre dans **Poste** avant de cliquer sur **Observer**. Le même choix existe pour **Tester la diffusion**. Sans poste connecté, les deux actions sont désactivées. Ouvrez le lanceur et attendez quelques secondes.

Après 30 secondes sans nouvelles, le poste disparaît de la liste. Une demande déjà réservée reste en attente pour ce poste. Si le lanceur a été fermé puis rouvert, son identifiant change. L’organisateur peut annuler la demande en attente avec **Arrêter**, puis en créer une pour le nouveau poste.

**Essai à deux postes.** Depuis le site, choisissez le premier poste et démarrez une observation. Sur le second, lancez-en une autre au clavier. Vérifiez que chaque QR commande uniquement sa propre vidéo. Appuyez sur **S** sur le premier poste et vérifiez que le second continue à diffuser.

## Lire le panneau du lanceur

Sur Mac, vous pouvez garder le profil « Basique » de Terminal. Le bandeau et le panneau d’observation ont leur propre fond sombre dans les terminaux compatibles ANSI. En dehors des cadres, les messages restent lisibles sur fond clair et sombre.

À la première ouverture, la préparation du lanceur peut prendre environ une minute. Pendant l’attente et le démarrage, un symbole tourne à côté de la pastille. Attendez le message **Diffusion en cours** avant de scanner le QR. Le rappel **[S]** reste visible tant que vous pouvez demander l’arrêt.

Exemple avec un code déjà enregistré et l’adresse du QR masquée.

```text
╔══════════════════════════════════════════════════════════╗
║  ◆  L O L   W A T C H                                    ║
║  LoL Watch — observation d’un ami EUW                    ║
╚══════════════════════════════════════════════════════════╝
  LoL ouvert et connecté à l'accueil.
  Le joueur doit être dans ta liste d'amis et en partie depuis ~3 min.
  Code valable jusqu'à 18:30
✔ Agent connecté au serveur. Ctrl+C déconnecte l'agent sans fermer le jeu.

  Riot ID de ton ami (Pseudo#TAG), ou Entrée pour quitter : MidOrFeed#EUW
  Recherche de la partie…
  Page du QR (ouverture dans le navigateur) : …
┌─ MidOrFeed#EUW ──────────────────────────────────────────────┐
│  ● Diffusion en cours. Scanne le QR avec ton téléphone.      │
│  [S] Appuie sur S pour arrêter l'observation.                │
│  [1-0] joueurs  [C] caméra  [H] aide                         │
└──────────────────────────────────────────────────────────────┘
```

## Piloter la caméra

**Depuis l’administration**, dépliez **Caméra** dans la carte de la diffusion en cours. Chaque carte garde son panneau ouvert ou fermé lors des actualisations. Le même bloc est accessible sur la page qui affiche le QR.

**Sur téléphone ou ordinateur**, scannez le QR ou choisissez **Ouvrir le lecteur**. Le bloc **Caméra** apparaît sous la vidéo ou à sa droite dès que le jeu répond. Choisissez un champion dans **Bleus** ou **Rouges** pour le suivre. Si son nom est inconnu, utilisez son numéro dans l’équipe. La **Vidéo directe** de secours peut ouvrir uniquement le lecteur MediaMTX.

**Au clavier dans le lecteur**, quittez le champ d’adresse, puis appuyez sur **H** pour afficher ou masquer l’aide. Les touches de caméra du tableau fonctionnent aussi dans le lecteur. La touche **S** reste réservée au lanceur.

**Toute personne qui a ce lien peut piloter la caméra.** Partagez-le uniquement avec le groupe concerné. Tous les spectateurs de cette session voient le même cadrage et le dernier résultat. Le poste traite une seule commande à la fois. Attendez quelques secondes avant de renvoyer une commande. L’arrêt reste accessible avec **S** dans le lanceur ou **Arrêter** dans l’administration.

Quand **Diffusion en cours** apparaît, cliquez dans la fenêtre du lanceur (`--prof` ou `--watch`). Si le jeu accepte les commandes, le rappel **[1-0] joueurs  [C] caméra  [H] aide** s’affiche sous **[S]**. Appuyez directement sur les touches, sans valider par Entrée.

| Touche | Action |
| --- | --- |
| **1 à 5** | Suivre le joueur 1 à 5 de l’équipe bleue. |
| **6, 7, 8, 9, 0** | Suivre le joueur 1 à 5 de l’équipe rouge, dans cet ordre. |
| **C** | Passer au mode suivant parmi les modes acceptés (`top`, `focus`, `fps`, `tps`). |
| **L** | Détacher la caméra ou la rattacher au joueur suivi. |
| **Espace** | Mettre en pause ou reprendre la lecture. |
| **← / →** | Reculer ou avancer de 10 secondes. |
| **+ / −** | Doubler ou diviser par deux la vitesse, de ×0,25 à ×8. |
| **I** | Afficher ou masquer toute l’interface. |
| **T** | Afficher ou masquer le tableau des scores. |
| **M** | Afficher ou masquer la mini-carte. |
| **B** | Afficher ou masquer les barres de vie des champions. |
| **F** | Activer ou désactiver le brouillard de guerre. |
| **H** | Afficher l’aide dans le panneau. |
| **S** | Demander l’arrêt de l’observation, même pendant l’attente ou le démarrage. |

Vous pouvez utiliser le pavé numérique. Sur un clavier AZERTY, la rangée de chiffres permet de sélectionner un joueur sans Majuscule, sur Mac comme sur Windows. Sous Windows, la touche **6** sélectionne un joueur même si elle porte aussi **−** : utilisez **−** du pavé numérique pour ralentir.

**En direct**, le jeu peut refuser certaines commandes ou ne proposer aucun contrôle. Le lanceur réessaie automatiquement la détection toutes les dix secondes pendant la diffusion. Vous pouvez continuer à regarder et régler la caméra dans la fenêtre du jeu. Un test de diffusion sans partie ne propose aucune commande du jeu.

**Activation automatique.** Au démarrage, le lanceur active si nécessaire `EnableReplayApi=1` dans la section `[General]` de `Config/game.cfg`. Il met aussi à jour le réglage synchronisé dans `Config/PersistedSettings.json` si la section correspondante existe. Avant la première modification de chaque fichier, il en conserve une copie dans le même dossier avec le suffixe `.lolwatch-sauvegarde`. Si le spectateur est déjà ouvert, le changement prendra effet à sa prochaine ouverture.

**Pour revenir en arrière**, fermez le lanceur et LoL. Dans le dossier `Config` de l’installation, remettez `EnableReplayApi=0` dans `game.cfg` et la valeur `"0"` dans le réglage synchronisé s’il existe. Vous pouvez aussi remplacer chaque fichier modifié par sa sauvegarde (`game.cfg.lolwatch-sauvegarde` ou `PersistedSettings.json.lolwatch-sauvegarde`). Cette restauration annule aussi les autres changements de réglages effectués depuis la sauvegarde. Le lanceur conserve les copies d’origine et réactive le contrôle au prochain lancement en mode observation.

## Dépannage

- **Cadres illisibles ou symboles remplacés par des carrés** — Ouvrez un terminal dans le dossier extrait. Sur Mac ou Linux, lancez `LOLWATCH_ASCII=1 bash lol-watch.sh`. Dans PowerShell sous Windows, définissez `$env:LOLWATCH_ASCII = '1'` puis lancez `.\lol-watch.cmd`. Les cadres utilisent alors `+`, `-` et `|`.
- **Couleurs peu lisibles ou animation gênante** — Sur Mac ou Linux, lancez `NO_COLOR=1 bash lol-watch.sh`. Sous Windows, définissez `$env:NO_COLOR = '1'` dans PowerShell puis lancez `.\lol-watch.cmd`. Les états s’affichent ligne par ligne, sans couleur ni animation. Ouvrez un nouveau terminal pour retrouver l’affichage habituel.
- **« Code d'accès expiré. Demande un nouveau code à l'organisateur. »** Le serveur vérifie l’heure d’expiration. Le lanceur efface le code expiré enregistré et vous invite à coller le nouveau. Si le lanceur signale une autre séance, vérifiez OBS et le jeu avant de le rouvrir.
- **« Capacité atteinte : 6 observations en cours. Réessaie dans quelques minutes. »** Le nombre affiché dépend de la séance. Attendez qu’une place se libère, puis saisissez à nouveau le Riot ID. Vous pouvez garder le même code tant qu’il est valide.
- **Mac et ZIP** — Si Gatekeeper bloque le lanceur, vérifiez sa provenance, puis clic droit → Ouvrir. Si nécessaire, dans Terminal depuis le dossier extrait, lancez `bash lol-watch.command`.
- **SDK ou Windows** — [Installation manuelle du SDK](https://dotnet.microsoft.com/fr-fr/download/dotnet/10.0) (`.pkg` sur Mac). Si Smart App Control bloque, utilisez un poste autorisé.
- **Code refusé ou site absent** — Vérifiez la séance. Pour remplacer le code, lancez `./lol-watch.command --nouveau-code` ou `.\lol-watch.cmd -NouveauCode`.
- **OBS ou image noire** — Vérifiez WebSocket, l’autorisation d’écran et la fenêtre du jeu visible. Relancez OBS après tout changement de permission.
- **Partie introuvable** — Vérifiez le tag EUW, l’amitié acceptée, le délai Riot et l’accueil de LoL. En cas d’arrêt refusé, quittez le spectateur manuellement.
- **Safari** — Touchez Lecture, puis Activer le son. Essayez le lecteur MediaMTX ou passez de la 4G au Wi-Fi et scannez de nouveau.
