# Regarder la partie d’un ami sur iPhone

Le site fonctionne **uniquement pendant la séance**. Gardez le code reçu confidentiel. Le téléphone peut utiliser la 4G ou le Wi-Fi. Vous n’avez besoin ni de Docker ni d’un compte administrateur sur le site.

**Plusieurs personnes peuvent observer en même temps**, chacune sur son poste avec son lanceur et son QR. Sur un même poste, arrêtez l’observation avec **S** et attendez sa fin avant d’en lancer une autre.

## Avant la première partie

- Utilisez **macOS 13 ou plus récent** (Apple Silicon ou Intel) ou **Windows 10/11 x64**. Sous Windows, le lanceur s’arrête si Smart App Control est actif. Sous Linux, le lanceur vérifie les prérequis jusqu’à LoL, que Riot ne propose pas sur ce système.
- Installez [OBS Studio 30 ou plus récent](https://obsproject.com/fr/download). Ouvrez-le une fois, terminez l’assistant et activez le serveur **avec authentification** dans **Outils → Paramètres du serveur WebSocket**. Sur Mac, autorisez OBS dans **Réglages Système → Confidentialité et sécurité → Enregistrement de l’écran**. Quittez toute diffusion en cours.
- Ouvrez [League of Legends](https://www.leagueoflegends.com/fr-fr/download/), connectez-vous et restez à l’accueil. Ajoutez le joueur EUW à vos amis. Depuis le patch 16.24, seuls les amis sont observables. Attendez environ **3 minutes** après le début de la partie.

## À chaque séance

1. Extrayez tout le projet. Double-cliquez sur **`lol-watch.command`** sur Mac ou **`lol-watch.cmd`** sur Windows. Si le SDK .NET manque, tapez **O** pour l’installer dans ce dossier.
2. À la première demande, collez le code reçu et appuyez sur Entrée. La saisie est invisible. Le code est conservé pour votre compte. Il change à chaque séance.
3. Saisissez le Riot ID **`Pseudo#TAG`** et validez. Gardez la fenêtre du lanceur ouverte. OBS sélectionne le profil et la collection `LoL Watch` et le navigateur affiche le QR.
4. Attendez **Diffusion en cours** et vérifiez que l’aperçu OBS montre uniquement le jeu. Scannez le QR avec l’iPhone en 4G. Dans Safari, touchez **Activer le son**. Toute personne disposant du lien peut voir la partie.
5. Pour arrêter, appuyez sur **S** dans le lanceur et attendez **Observation terminée**. Saisissez un autre Riot ID ou appuyez sur Entrée pour quitter. Fermer Safari ne coupe pas la diffusion.

**Essai à deux postes.** Lancez une observation sur le premier poste, puis une autre sur le second sans fermer la première. Scannez chaque QR et vérifiez les deux vidéos. Arrêtez la première avec **S** et vérifiez que la seconde continue avant de l’arrêter à son tour.

## Dépannage

- **Mac et ZIP** — Si Gatekeeper bloque le lanceur, vérifiez sa provenance, puis clic droit → Ouvrir. Si nécessaire, dans Terminal depuis le dossier extrait, lancez `bash lol-watch.command`.
- **SDK ou Windows** — [Installation manuelle du SDK](https://dotnet.microsoft.com/fr-fr/download/dotnet/10.0) (`.pkg` sur Mac). Si Smart App Control bloque, utilisez un poste autorisé.
- **Code refusé ou site absent** — Vérifiez la séance. Pour remplacer le code, lancez `./lol-watch.command --nouveau-code` ou `.\lol-watch.cmd -NouveauCode`.
- **OBS ou image noire** — Vérifiez WebSocket, l’autorisation d’écran et la fenêtre du jeu visible. Relancez OBS après tout changement de permission.
- **Partie introuvable** — Vérifiez le tag EUW, l’amitié acceptée, le délai Riot et l’accueil de LoL. En cas d’arrêt refusé, quittez le spectateur manuellement.
- **Safari** — Touchez Lecture, puis Activer le son. Essayez le lecteur MediaMTX ou passez de la 4G au Wi-Fi et scannez de nouveau.
