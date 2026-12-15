# Piloter un déploiement depuis un Mac ou Linux

[Accueil](../README.md) · [Prérequis Scaleway](REPRENDRE-LE-PROJET.md#pour-déployer-sur-scaleway) · [Parcours Windows](DEPLOYER-SUR-SCALEWAY.md)

Le poste de commande crée le site, le met à jour et supprime les ressources. Gardez **le même clone Git privé sur le même poste** jusqu’au contrôle de la facturation. Si vous avez déjà un code invité et souhaitez seulement diffuser, ouvrez [le lanceur de diffusion](OBSERVER-UNE-PARTIE.md).

## Préparer le poste une fois

1. Utilisez un compte personnel, une session graphique et un dossier local hors synchronisation. Ouvrez Terminal à la racine du clone, là où se trouve `LoLWatch.slnx`. Les chemins avec espaces sont acceptés. Évitez les virgules dans le chemin des montages Docker.
2. Installez Git et [PowerShell 7 pour macOS](https://learn.microsoft.com/fr-fr/powershell/scripting/install/installing-powershell-core-on-macos). Identifiez la puce dans **À propos de ce Mac**. Téléchargez le paquet signé `osx-arm64.pkg` pour une puce Apple ou `osx-x64.pkg` pour Intel. Sous Linux, utilisez [le paquet de votre distribution](https://learn.microsoft.com/fr-fr/powershell/scripting/install/linux-overview). Rouvrez le terminal. PowerShell installé sur le poste peut utiliser directement la saisie masquée, le presse-papiers et le navigateur.
3. Lancez [Docker Desktop](https://www.docker.com/products/docker-desktop/) avec accès au dossier du clone ou utilisez Docker Engine local sous Linux. Vérifiez que le compte peut utiliser Docker sans `sudo`. Sur une machine ARM, la construction doit pouvoir exécuter des étapes `linux/amd64` pour les machines du cluster. Terraform, kubectl et Helm sont fournis par les scripts.
4. Sur Mac, `pbcopy` et `pbpaste` sont intégrés. Sous Linux, installez `wl-clipboard` pour Wayland ou `xclip` pour X11, et `xdg-utils` pour le navigateur. Désactivez toute collecte de l’historique du presse-papiers. Sur Mac, désactivez aussi **Handoff** pour éviter que le [presse-papiers universel](https://support.apple.com/fr-fr/102430) transmette les accès aux appareils proches.
5. Vérifiez le poste et répétez les trois opérations avec des valeurs fictives. Ces simulations ne nécessitent ni Docker actif, ni compte, ni accès au presse-papiers.

```bash
pwsh --version
git --no-optional-locks status --short --branch
bash cloud/demarrer.sh -Simulation
bash cloud/mettre-a-jour.sh -Simulation
bash cloud/supprimer.sh -Simulation
```

Sur Mac, vous pouvez aussi ouvrir les fichiers `.command` du dossier [cloud](../cloud/) depuis le Finder. Si le droit d’exécution manque, exécutez une fois `chmod u+x cloud/*.command cloud/*.sh` dans le clone de confiance. Si macOS bloque l’ouverture, vérifiez l’origine du dépôt et utilisez les commandes Bash ci-dessous. **Un double-clic lance le parcours réel.**

## Démarrer

Vérifiez [les droits, les quotas, les coûts et les mots de passe](REPRENDRE-LE-PROJET.md#pour-déployer-sur-scaleway). Préparez le fichier de configuration sans écraser un fichier existant.

```bash
cp -n infra-kapsule/terraform.tfvars.example infra-kapsule/terraform.tfvars
```

Renseignez [les cinq champs du projet](REPRENDRE-LE-PROJET.md#préparer-kapsule). **Aucun secret** dans ce fichier, une commande, une variable exportée ou l’historique du terminal. Utilisez uniquement les invites masquées. Sur Mac et Linux, le [masquage ne chiffre pas la saisie en mémoire](https://learn.microsoft.com/fr-fr/dotnet/fundamentals/runtime-libraries/system-security-securestring). Utilisez un poste de confiance. Ne partagez ni le dossier `.tools`, ni l’état et les plans Terraform. Ils peuvent contenir des accès au cluster.

Ouvrez **demarrer.command** ou lancez la commande suivante.

```bash
bash cloud/demarrer.sh
```

1. Saisissez les deux clés Scaleway et le mot de passe PostgreSQL. Gardez-les pour la suppression. Choisissez **O** pour générer les jetons, puis saisissez la clé Riot et le mot de passe de supervision. Si le déploiement existe déjà, choisissez la mise à jour pour conserver les accès.
2. Relisez le plan et contrôlez le projet et la zone. Sur un projet neuf, confirmez par **O** uniquement les six créations attendues, sans suppression. Prévoyez environ 20 minutes. Dès cette confirmation, des ressources peuvent être facturées, même si le démarrage échoue.
3. Transmettez uniquement le **code invité** aux postes de diffusion par un canal privé. Il est valable 4 h. Les spectateurs reçoivent uniquement le lien du lecteur ou son QR. Une fois la transmission effectuée, appuyez sur Entrée pour copier le **jeton admin** généré. Conservez-le dans votre gestionnaire de mots de passe et collez-le dans l’administration du **site**.
4. Après chaque copie, un processus tente de vider le presse-papiers au bout de **120 secondes** si le texte est toujours identique. Un historique, une synchronisation, une fermeture de session ou la mise en veille peuvent empêcher l’effacement complet. Sur Mac et Linux, une seconde copie strictement identique ne peut pas être distinguée de la première. Vérifiez l’effacement et remplacez les accès en cas de fuite.
5. Vérifiez les adresses HTTPS affichées. Le navigateur ouvre Grafana et Prometheus. Si nécessaire, ouvrez leurs liens manuellement. Connectez-vous avec `admin` et le mot de passe de supervision. Le [poste de diffusion](OBSERVER-UNE-PARTIE.md) avec LoL et OBS peut être un autre Mac ou un PC Windows.

### Tunnels facultatifs

Ouvrez chaque tunnel dans un terminal distinct, depuis la racine du clone. Attendez la confirmation de redirection avant de consulter l’adresse locale. Fermez chaque tunnel avec **Ctrl+C**. Ces accès sont limités à la boucle locale. Le tunnel Prometheus contourne la protection web de Caddy, utilisez-le uniquement sur un poste de confiance.

| Service | Commande | Adresse locale |
| --- | --- | --- |
| Grafana | `pwsh -NoProfile -File ./scripts/grafana.ps1` | `http://localhost:3000` |
| Prometheus | `pwsh -NoProfile -File ./scripts/prometheus.ps1` | `http://127.0.0.1:9090/targets` |

## Mettre à jour

Vérifiez la révision Git à publier. Ouvrez **mettre-a-jour.command** ou lancez `bash cloud/mettre-a-jour.sh`. L’image du site provient du commit courant. Les manifestes viennent du dossier de travail. La mise à jour conserve les accès et leur échéance. Si le remplacement du relais est bloqué, attendez la fin des directs.

Pour [changer le nom du site](REPRENDRE-LE-PROJET.md#changer-le-nom-du-site) hors diffusion, utilisez par exemple `bash cloud/mettre-a-jour.sh -Domaine live`. Après le contrôle HTTPS, renouvelez le code avec `pwsh -NoProfile -File ./scripts/access-code.ps1`. Cette opération remplace le code pour tous et redémarre l’API. Sur Mac, rouvrez le lanceur avec `bash lol-watch.command --nouveau-code`.

## Supprimer le déploiement

1. Arrêtez les observations, vérifiez OBS et fermez les tunnels. **L’expiration du code ne coupe pas la facturation.** Même après un démarrage partiel, ouvrez **supprimer.command** ou lancez `bash cloud/supprimer.sh`.
2. Ressaisissez les accès Scaleway et PostgreSQL. Le script peut retirer la supervision avant confirmation. Vérifiez le plan, puis répondez **O** pour supprimer la sauvegarde HTTPS et les ressources indiquées. **N** laisse l’infrastructure en place.
3. Attendez **State Terraform vide** et **Déploiement terminé**. [Vérifiez ensuite les ressources et la facturation](REPRENDRE-LE-PROJET.md#contrôler-la-facturation). En cas d’erreur, conservez le clone et suivez [la procédure de reprise](REPRENDRE-LE-PROJET.md#reprendre-après-un-échec).
