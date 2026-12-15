# Reprendre le projet à partir du dépôt

[Accueil](../README.md) · [Architecture et lexique](ARCHITECTURE.md) · [État du projet](AVANCEMENT.md)

Vous avez déjà un QR ou un code invité ? Passez directement à [Regarder une partie](OBSERVER-UNE-PARTIE.md).
Si vous avez uniquement le dépôt, commencez par diffuser une horloge en local. Ce test permet de vérifier l’image et le son sans compte Riot.

1. [Essayer sur un seul PC](#1-essai-local-sur-un-seul-pc)
2. [Déployer sur Scaleway](#2-déploiement-kapsule-de-bout-en-bout)
3. [Développer et vérifier](#3-développer-et-vérifier)

## Prérequis à cocher

Cochez uniquement les lignes de votre parcours. Exécutez les commandes depuis la racine du dépôt, là où se trouve [LoLWatch.slnx](../LoLWatch.slnx).

### Pour un premier essai sur PC

- [ ] Récupérez le projet complet dans un dossier accessible en écriture. Une archive extraite suffit en local. Pour Kapsule, utilisez un clone Git avec son historique.
- [ ] Utilisez Windows 10 ou 11 x64 et Windows PowerShell 64 bits. Vérifiez que le poste autorise l’exécution d’un programme compilé localement.
- [ ] Installez [Docker Desktop](https://www.docker.com/products/docker-desktop/) avec les conteneurs Linux et Compose 2.24.4 ou plus récent. Démarrez-le.
- [ ] Installez le [kit de développement .NET](https://dotnet.microsoft.com/fr-fr/download/dotnet/10.0) **10.0.403** x64 dans le chemin système. La copie isolée du lanceur invité ne suffit pas à l’installateur local.
- [ ] Installez [OBS Studio](https://obsproject.com/fr/download) 30 ou plus récent. Activez le serveur WebSocket avec authentification dans **Outils**. Gardez son port de commande local, par défaut 4455.
- [ ] Connectez le PC à un réseau privé de confiance avec une adresse IPv4 et une passerelle. Prévoyez Internet pour les téléchargements. Un téléphone sur le même réseau est facultatif.

### Pour une vraie partie

- [ ] Installez [League of Legends](https://www.leagueoflegends.com/fr-fr/download/). Connectez le compte qui a le joueur du serveur Europe de l’Ouest (EUW) dans ses amis. Restez à l’accueil du jeu.
- [ ] Demandez au joueur son Riot ID complet, par exemple `Pseudo#TAG`. Attendez qu’il soit en partie depuis environ trois minutes. Ce délai est indicatif.
- [ ] Obtenez une clé de développement sur le [portail Riot](https://developer.riotgames.com/) le jour de l’essai. Elle [expire après 24 h](https://developer.riotgames.com/docs/portal#development-api-keys). Le site en a besoin pour rechercher la partie. Les spectateurs peuvent ouvrir le lien sans clé.

### Pour déployer sur Scaleway

- [ ] Utilisez un clone [Git](https://git-scm.com/downloads) privé et Docker Desktop en mode Linux ou Docker Engine local sous Linux. Sur Windows, utilisez Windows PowerShell 5.1. Pour un Mac Apple Silicon ou Intel et pour Linux, suivez le [guide de préparation avec PowerShell 7](DEPLOYER-DEPUIS-MAC-LINUX.md#préparer-le-poste-une-fois). Le poste de diffusion peut être distinct.
- [ ] Choisissez votre propre projet Scaleway. Relevez son identifiant. Préparez la clé d’accès et la clé secrète d’une même paire de clés API. Vérifiez les droits de gestion des ressources ci-dessous, y compris leur suppression.
- [ ] Vérifiez les quotas et la disponibilité dans la région et la zone visées. Prévoyez un réseau privé, un cluster Kapsule, un groupe de **1 à 3 machines DEV1-M** avec disque local et IPv4 publique, les règles de pare-feu, une base privée **DB-DEV-S** et un registre privé d’images.
- [ ] Vérifiez les droits de publication et de lecture du registre, ainsi que l’administration du cluster pour les rôles et les définitions de ressources de supervision.
- [ ] Consultez les tarifs et les ressources déjà facturées du projet avant de commencer. Dressez l’inventaire initial pour pouvoir vérifier ensuite que vous avez supprimé toutes les ressources du déploiement.
- [ ] Préparez un mot de passe PostgreSQL de 16 à 128 caractères ASCII parmi lettres, chiffres, `-` et `_`. Incluez une majuscule, une minuscule, un chiffre et un des deux signes.
- [ ] Choisissez un mot de passe distinct pour Grafana et Prometheus, de 16 caractères minimum et 72 octets UTF-8 maximum. Gardez les accès dans un gestionnaire de mots de passe.

### Pour développer

- [ ] Installez le kit de développement (SDK) .NET indiqué dans [global.json](../global.json). Prévoyez un accès à NuGet pour télécharger les dépendances.
- [ ] Pour le lecteur, installez Node.js avec son lanceur de tests intégré. Pour les essais de persistance, préparez un serveur PostgreSQL local et une base jetable.
- [ ] Pour simuler le déploiement, utilisez Windows PowerShell 5.1 ou PowerShell 7 et les fichiers du dépôt. Le test local de restauration des certificats utilise aussi Python 3.10+ et OpenSSL (inclus avec Git pour Windows à son emplacement standard). Les contrôles de rendu des manifestes nécessitent Docker.

## 1. Essai local sur un seul PC

Gardez LoL fermé pour le premier essai. Le [guide local](TEST-LOCAL.md) détaille les réglages du pare-feu et la désinstallation.

### Vérifier la diffusion sans Riot

1. Dans OBS, arrêtez les sorties en cours. Créez une collection de test distincte et une scène nommée exactement `LoL Watch`. Désactivez le micro et les captures du bureau.
2. Installez le site et l’agent. Acceptez le chemin proposé si le jeu est absent. Pour un téléphone, limitez l’ouverture des ports au réseau privé.

```powershell
.\installer\1-Installer.cmd
```

3. Attendez **Installation terminée**. Démarrez les services et choisissez **2**.

```powershell
.\installer\2-Demarrer.cmd
```

4. Laissez l’agent ouvert. Revenez dans la fenêtre de démarrage et appuyez sur **C**. Collez le jeton dans **Clé d’accès administrateur** sur le PC sous 60 s. Cliquez sur **Se connecter**.
5. Cliquez sur **Ouvrir la fenêtre de test**. [Capturez cette fenêtre dans OBS](TEST-DIFFUSION.md#choisir-la-fenêtre-capturée). Activez le son de test et vérifiez le niveau audio.
6. Attendez que le poste apparaisse. Cliquez sur **Tester la diffusion** puis, une fois la diffusion active, sur **Ouvrir le lecteur** et **Se connecter**. Activez le son de la vidéo. Vérifiez que l’horloge avance et que la tonalité retentit chaque seconde.
7. Cliquez sur **Arrêter** dans l’administration. Attendez **Terminée**, vérifiez qu’OBS ne diffuse plus, puis arrêtez les services.

```powershell
.\installer\3-Arreter.cmd
```

### Passer au jeu

1. Ouvrez LoL jusqu’à l’accueil. Relancez le script de démarrage de l’étape 3 et choisissez **1**.
2. Saisissez la clé Riot à l’invite masquée. Reconnectez-vous avec **C**. Saisissez le Riot ID et choisissez **Observer**.
3. L’agent prépare la capture du jeu dans sa propre collection. Vérifiez la carte, le son et le nouveau QR. Répétez l’étape 7 avant de passer au cloud.

Après une modification du code, relancez l’installation à l’arrêt. Le démarrage réutilise les binaires et l’image locale. Il ne les reconstruit pas.

### Si vous utilisez macOS ou Linux

Pour piloter un déploiement, suivez le [parcours Mac ou Linux](DEPLOYER-DEPUIS-MAC-LINUX.md). Pour diffuser avec un code invité sur **macOS 13 ou plus récent**, utilisez [le lanceur Mac](OBSERVER-UNE-PARTIE.md). Sur **Linux**, vous pouvez administrer le site et regarder le direct. LoL ne fournit pas de client Linux pour cette observation.

Pour un essai manuel sur le même ordinateur, utilisez le SDK, OBS et Compose. Dans une copie locale de [l’exemple](../.env.example) nommée `.env`, remplacez les trois jetons par des valeurs différentes (16 à 256 lettres ASCII, chiffres, `-` ou `_`). Pour l’horloge, ajoutez `TEST_STREAM_ONLY=true` et laissez `RIOT_API_KEY` vide. Gardez les adresses de boucle locale. Le port média 8189 est publié sur toutes les interfaces par [Compose](../compose.yaml). Limitez-le au réseau de confiance.

```bash
docker compose up --build -d
dotnet run --project src/LoLWatch.Agent -c Release -- --server http://localhost:5080
```

Saisissez les jetons d’agent et de publication à l’invite. Ouvrez `http://localhost:5080` sur la même machine. Connectez-vous avec le jeton admin et reprenez le [test de diffusion](TEST-DIFFUSION.md#choisir-la-fenêtre-capturée). Pour une partie sur Mac, autorisez OBS à capturer la fenêtre, désactivez le mode test et fournissez une clé Riot valide avant de redémarrer les services. Après **Arrêter**, quittez l’agent avec **Ctrl+C** puis fermez les services.

```bash
docker compose down
```

Gardez `.env` privé. Retirez les valeurs sensibles après usage. Le déploiement Kapsule utilise des invites masquées indépendantes de ce fichier.

## 2. Déploiement Kapsule de bout en bout

Kapsule héberge le site et le relais sur un groupe de machines, le **cluster**. Le jeu et OBS restent sur le poste de diffusion. Une fois le premier déploiement terminé, vous pouvez suivre le [guide rapide Scaleway](DEPLOYER-SUR-SCALEWAY.md) pour les suivants.

Les scripts fournissent trois outils dans des conteneurs. Terraform crée et supprime les ressources. Son fichier d’état les associe au projet. Le client Kubernetes, kubectl, communique avec le cluster. Helm installe la supervision. **Conservez le même dossier privé jusqu’au contrôle final**, y compris après un échec.

### Commandes selon le poste

Les étapes ci-dessous présentent les commandes Windows. Sur Mac ou Linux, [préparez PowerShell 7 et le presse-papiers](DEPLOYER-DEPUIS-MAC-LINUX.md) avant de poursuivre. Sur Mac, désactivez Handoff et les gestionnaires d’historique avant toute copie de code. Les lanceurs acceptent les mêmes options, dont `-Simulation` et, pour les deux premières commandes, `-Domaine live`.

| Action | Windows | Finder sur Mac | Terminal sur Mac ou Linux |
| --- | --- | --- | --- |
| Démarrer | `.\cloud\demarrer.cmd` | `cloud/demarrer.command` | `bash cloud/demarrer.sh` |
| Mettre à jour | `.\cloud\mettre-a-jour.cmd` | `cloud/mettre-a-jour.command` | `bash cloud/mettre-a-jour.sh` |
| Supprimer | `.\cloud\supprimer.cmd` | `cloud/supprimer.command` | `bash cloud/supprimer.sh` |

Pour les blocs PowerShell et les fichiers `.ps1`, ouvrez `pwsh -NoProfile` à la racine du dépôt. Depuis Bash ou zsh, vous pouvez aussi utiliser `pwsh -NoProfile -File ./scripts/access-code.ps1` pour renouveler un code hors diffusion, ou [ouvrir les tunnels de supervision](DEPLOYER-DEPUIS-MAC-LINUX.md#tunnels-facultatifs).

### Préparer Kapsule

Vérifiez la version locale à déployer. Utilisez un clone propre pour que les sources du site correspondent à la révision Git (le commit courant). Si le dossier contient déjà un état Terraform, des plans ou un fichier de connexion au cluster, identifiez le déploiement concerné avant toute opération. Ne recopiez pas les fichiers d’accès d’un tiers.

```powershell
git --no-optional-locks status --short --branch
git rev-parse --short HEAD
if (-not (Test-Path .\infra-kapsule\terraform.tfvars)) {
    Copy-Item .\infra-kapsule\terraform.tfvars.example .\infra-kapsule\terraform.tfvars
}
```

Ouvrez `infra-kapsule/terraform.tfvars` dans un éditeur. Utilisez [l’exemple du dépôt](../infra-kapsule/terraform.tfvars.example) et [les règles de validation](../infra-kapsule/variables.tf).

| Champ | Valeur à renseigner |
| --- | --- |
| `project_id` | Identifiant UUID du projet Scaleway. Remplacez les zéros de l’exemple. |
| `equipe` | Nom unique de 3 à 24 lettres minuscules, chiffres et tirets. Commencez et terminez par une lettre ou un chiffre. |
| `version_k8s` | Version Kubernetes proposée dans la console pour cette région. `1.37.4` est la valeur d’exemple. Vérifiez sa disponibilité. |
| `region` | `fr-par`, `nl-ams` ou `pl-waw`. |
| `zone` | Zone de cette même région, par exemple `fr-par-1` pour `fr-par`. |

Ne placez aucun secret dans ce fichier. Le moteur par défaut est `PostgreSQL-16`. Vérifiez sa disponibilité. Le nom de l’équipe sert à identifier le réseau `pn-EQUIPE`, le cluster et le registre `lol-EQUIPE`, le groupe `workers-EQUIPE` et la base `lol-db-EQUIPE`.

### Créer et ouvrir les accès

```powershell
.\cloud\demarrer.cmd
```

1. Prévoyez environ 20 minutes. Saisissez les deux clés Scaleway et le mot de passe PostgreSQL. Conservez-les pour la suppression. Le script demande ensuite si vous souhaitez générer les jetons.
2. Choisissez **O** pour générer les trois jetons. Avec **N**, préparez trois valeurs distinctes de 16 à 256 lettres ASCII, chiffres, `-` ou `_`. Saisissez la clé Riot, les jetons si nécessaire, puis le mot de passe Grafana.
3. Relisez le plan. Sur un état neuf, vérifiez les six créations du [module](../infra-kapsule/main.tf) et l’absence de suppression. Vérifiez le projet, les noms et la zone. Confirmez par **O** ou refusez par **N**.
4. Le script publie le site depuis le dossier local, déploie le relais et la supervision, puis vérifie `/health` en HTTPS. Attendez la copie du code invité. Si le script échoue après le début de la création, passez à [la reprise après échec](#reprendre-après-un-échec).
5. Transmettez uniquement le **code invité** aux postes concernés, en privé. Si vous êtes seul, conservez-le dans votre gestionnaire de mots de passe. La copie s’efface après 120 s si elle est encore en place.
6. Si vous avez choisi **O** pour les jetons, appuyez ensuite sur Entrée pour copier le **jeton admin**. Gardez-le en privé et collez-le sous 120 s dans le site affiché. Avec **N**, utilisez le jeton admin choisi à l’étape 2.
7. Ouvrez le site affiché en HTTPS. Les deux adresses de supervision s’ouvrent dans le navigateur par défaut. Ouvrez-les manuellement si nécessaire. Vérifiez l’administration du site, le tableau **LoL Watch — API et relais** de Grafana et les cibles de Prometheus. Les deux outils de supervision utilisent `admin` et le même mot de passe Grafana.

**Quels accès transmettre ?** Le code invité permet de diffuser depuis le lanceur. Il contient le jeton de publication. Sa durée limitée ne protège pas ce jeton en cas de fuite. Pour regarder uniquement, transmettez le lien du lecteur ou le QR au groupe concerné. Le jeton admin reste sur le poste de commande.

Le lanceur `cloud\demarrer.cmd` nécessite une clé Riot. Pour un cluster de test avec l’horloge, suivez le [déploiement manuel](DEPLOIEMENT-KUBERNETES.md#procédure) avec l’option `-TestStreamOnly`.

### Observer et mettre à jour

1. Sur le poste de diffusion, [ouvrez le lanceur](OBSERVER-UNE-PARTIE.md) et collez le code invité. Il dure 4 h à compter de sa création. Saisissez le Riot ID ou choisissez le poste depuis l’administration.
2. Lorsque la diffusion démarre, scannez son QR sur téléphone en réseau mobile. Activez le son et vérifiez la carte. Si la caméra est disponible, suivez un champion. Tous les lecteurs du lien partagent le cadrage.
3. Pour publier une nouvelle version, vérifiez le commit courant et le fichier de connexion `.tools/kubeconfig-lol.yaml`. Gardez le direct ouvert et lancez la mise à jour depuis le PC organisateur.

```powershell
.\cloud\mettre-a-jour.cmd
```

L’image du site provient du **commit courant**. Les modifications locales du site en sont exclues. Les manifestes et les réglages de supervision proviennent du dossier de travail. Cette commande conserve les jetons et l’échéance du code. Elle ne renouvelle pas la clé Riot et ne met pas à jour les agents déjà ouverts.

Si le remplacement de MediaMTX est bloqué, attendez la fin des directs. Un changement de Caddy peut retarder les nouvelles connexions. Après **Mise à jour terminée**, vérifiez la continuité sur la même session et l’ouverture d’un autre lecteur. Consultez [les effets par composant](DEPLOIEMENT-KUBERNETES.md#mettre-à-jour-le-déploiement).

### Changer le nom du site

Le [stockage de Caddy](DEPLOIEMENT-KUBERNETES.md#certificats-https) survit aux remplacements de pods dans le même cluster. Un cluster recréé repart à vide, même si le fournisseur réattribue l’IP. Si le quota touche le nom du site, respectez le délai indiqué ou choisissez un préfixe court, par exemple `live`. Seuls les caractères `a` à `z` et `0` à `9` sont admis, de 1 à 8 caractères. Le nom devient `applive-IP.sslip.io`.

- **Avant la création**, vous pouvez lancer `.\cloud\demarrer.cmd -Domaine live`. Si le démarrage précédent s’est arrêté avant la remise des accès, gardez le même état Terraform. Hors diffusion, réutilisez cette commande, choisissez **N** à la proposition de mise à jour pour refaire le démarrage complet et relisez le plan. Conservez les mêmes accès à l’infrastructure. Ce parcours renouvelle les accès applicatifs si vous les régénérez.
- **Si le site est déjà déployé**, arrêtez les directs avant `.\cloud\mettre-a-jour.cmd -Domaine live`. Le changement d’origine remplace MediaMTX et Caddy. Attendez la vérification HTTPS de la nouvelle adresse puis lancez `.\scripts\access-code.ps1`. Le code précédent contient l’ancienne adresse. Partagez le nouveau code en privé et rouvrez chaque lanceur avec `.\lol-watch.cmd -NouveauCode` ou `bash lol-watch.command --nouveau-code` sur Mac. Le site conserve le jeton admin.
- **Ensuite**, une mise à jour sans `-Domaine` conserve le nom en service. Les domaines vidéo, Grafana et Prometheus sont indépendants. Si l’un d’eux est limité, attendez le délai communiqué pour ce nom.

### Supprimer les ressources

1. Arrêtez toutes les observations. Vérifiez l’état **Terminée**, l’arrêt d’OBS et la fermeture du spectateur. Fermez les éventuels tunnels. Conservez les mesures utiles sans lien de session ni accès.
2. Lancez la commande suivante, y compris si la création a échoué après confirmation.

```powershell
.\cloud\supprimer.cmd
```

3. Saisissez les deux clés Scaleway et le mot de passe PostgreSQL. Si le cluster répond, le script tente de retirer la supervision **avant** de demander la confirmation Terraform.
4. Relisez le plan de suppression. Un déploiement complet compte six ressources gérées. Un démarrage partiel peut en laisser moins. Confirmez par **O** uniquement pour les ressources de ce déploiement. Si le cluster répond, le script retire alors `lol/caddy-storage` avant la destruction. **N** laisse la sauvegarde et l’infrastructure en place.
5. Attendez **State Terraform vide** et **Déploiement terminé**. Le script conserve le fichier d’état courant et retire les plans de création et de suppression, la sauvegarde d’état et le fichier de connexion au cluster.

### Contrôler la facturation

- Dans la console Scaleway, sélectionnez le même projet et la même région. Comparez avec l’inventaire initial. Vérifiez la disparition du cluster, de ses machines et de leurs adresses publiques et disques. Vérifiez aussi le réseau privé, la base et le registre avec ses images.
- Ouvrez le suivi de consommation. Contrôlez que le **coût récurrent du déploiement est nul**. Recontrôlez après actualisation si les données sont décalées. Le montant déjà consommé peut rester visible.
- Si une ressource subsiste ou si la consommation continue d’augmenter, relevez son nom, son projet et l’heure. Rapprochez-la de l’état local avant toute suppression. Préservez les ressources des autres équipes. Un état Terraform vide ne suffit pas à prouver l’arrêt de la facturation.
- Après contrôle, révoquez les clés temporaires dédiées au déploiement. Ne partagez jamais les plans, l’état Terraform, le fichier de connexion ou les journaux bruts.

### Reprendre après un échec

| Situation | Action |
| --- | --- |
| Le démarrage détecte un déploiement actif | Choisissez **O** pour la mise à jour. **N** poursuit le démarrage complet avec risque de coupure et renouvellement du code. |
| Erreur de version ou de quota après confirmation | Gardez le dossier. Vérifiez les ressources déjà créées. Si vous abandonnez l’essai, lancez immédiatement la [suppression des ressources](#supprimer-les-ressources). |
| Certificat ou contrôle HTTPS en échec | Contrôlez les domaines, la résolution des noms et les ports 80 et 443. En cas de quota confirmé, évitez les recréations en boucle. Suivez la procédure pour [changer le nom du site](#changer-le-nom-du-site). |
| Code invité perdu ou expiré | Arrêtez les directs avant de [renouveler le code](DEPLOIEMENT-KUBERNETES.md#donner-laccès-au-poste-de-diffusion). Le nouveau code remplace l’ancien pour tout le groupe. L’expiration seule laisse au titulaire 30 min pour demander l’arrêt dans le même lanceur. |
| Cluster inaccessible ou suppression interrompue | Gardez les fichiers. Relancez la [suppression des ressources](#supprimer-les-ressources) depuis le même dossier après correction. Terraform peut continuer si le cluster ne répond plus. Si l’état manque ou ne correspond pas au projet, identifiez d’abord les ressources dans la console. Ne recréez pas un cluster pour les supprimer. |

Les guides [machine virtuelle](DEPLOIEMENT-SCALEWAY.md) et [Serverless](DEPLOIEMENT-SERVERLESS.md) décrivent deux variantes indépendantes. Le module Serverless seul ne transporte pas la vidéo.

## 3. Développer et vérifier

### Se repérer dans le dépôt

| Dossier | Responsabilité |
| --- | --- |
| [Core](../src/LoLWatch.Core/) | Modèles, contrats de mission et client des API Riot. |
| [Agent](../src/LoLWatch.Agent/) | Console, interface du client LoL, caméra, OBS et traitement des missions. |
| [Web](../src/LoLWatch.Web/) | API ASP.NET Core, sessions, choix du relais, génération des QR et pages du navigateur. |
| [Tests](../tests/) | Tests .NET xUnit et simulation JavaScript du lecteur. |
| [dev](../dev/) | `dev\web.cmd` démarre le site. `dev\agent.cmd` ouvre le menu local sans option ou lance l’agent avec les options indiquées. |
| [cloud](../cloud/) et [scripts](../scripts/) | Lanceurs de déploiement Windows, macOS et Linux et scripts PowerShell communs. |
| [installer](../installer/) | Installation locale et préparation du lanceur invité sous Windows. |
| [Infra Kapsule](../infra-kapsule/), [Kubernetes](../k8s/) et [k6](../k6/) | Ressources cloud, déploiement des services et scénario de charge. |
| [Variantes](../infra/) et [configuration du relais](../deploy/) | Machine virtuelle, conteneur Serverless et configuration Compose. |

Lisez [les parcours de bout en bout](ARCHITECTURE.md) puis [les contrats HTTP et le menu de développement](WEB-ET-OBS.md). Consultez [les changements](../CHANGELOG.md) et [les ressources tierces](../THIRD-PARTY-NOTICES.md).

### Compiler et tester sans base

Utilisez un nouveau terminal. La première ligne retire la variable de test PostgreSQL de cette fenêtre pour éviter toute suppression de tables. Avec un SDK Windows installé à la racine de `.tools/dotnet`, remplacez `dotnet` par `.\.tools\dotnet\dotnet.exe`. Vérifiez chaque résultat avant de poursuivre.

```powershell
$env:LOLWATCH_TEST_POSTGRES = $null
dotnet --version
dotnet restore LoLWatch.slnx --locked-mode
dotnet build LoLWatch.slnx --configuration Release --no-restore
dotnet test LoLWatch.slnx --configuration Release --no-build
dotnet format LoLWatch.slnx --verify-no-changes --no-restore
node --test tests/player.test.cjs
```

La restauration respecte les fichiers `packages.lock.json`. Les tests de session PostgreSQL sont ignorés sans la variable dédiée. Les tests du lecteur simulent le navigateur. Ils ne mesurent ni la vidéo ni le son.

### Ajouter les tests PostgreSQL

**Utilisez exclusivement une base locale vide et jetable.** À chaque scénario, [les tests](../tests/LoLWatch.Agent.Tests/PostgresSessionTests.cs) suppriment `lol_sessions` et `lol_agents`. N’utilisez jamais la base d’un déploiement.

1. Sur un serveur PostgreSQL local de développement, créez un rôle de test dédié puis attribuez-lui une base vide. Utilisez un compte autorisé à créer des rôles et des bases. Si le rôle existe déjà, vérifiez ses droits et sautez la première commande. Si la base existe déjà, choisissez un autre nom et reportez-le dans les deux blocs.

```powershell
createuser --host=localhost --pwprompt lolwatch_test
createdb --host=localhost --owner=lolwatch_test lolwatch_tests
```

2. Après la compilation Release, ouvrez PowerShell dans le dépôt. Adaptez au besoin le port et le nom du rôle. L’invite masque le mot de passe. La variable de test contient une chaîne de connexion Npgsql dans ce seul processus et ses enfants.

```powershell
$motDePasse = Read-Host 'Mot de passe du rôle de test local' -AsSecureString
try {
    $connexion = [System.Data.Common.DbConnectionStringBuilder]::new()
    $connexion['Host'] = 'localhost'
    $connexion['Port'] = 5432
    $connexion['Database'] = 'lolwatch_tests'
    $connexion['Username'] = 'lolwatch_test'
    $connexion['Password'] = [System.Net.NetworkCredential]::new('', $motDePasse).Password
    $env:LOLWATCH_TEST_POSTGRES = $connexion.ConnectionString
    dotnet test LoLWatch.slnx --configuration Release --no-build
}
finally {
    $env:LOLWATCH_TEST_POSTGRES = $null
    $connexion.Clear()
    $motDePasse.Dispose()
}
```

3. Vérifiez le bilan des tests et l’absence de scénarios PostgreSQL ignorés. Contrôlez en particulier l’attribution unique, les migrations, le plafond partagé, la présence des postes et la file caméra. `DATABASE_URL` configure le site en service. Elle ne déclenche pas ces tests.

### Contrôles hors ligne et hors cluster

Faites une répétition sans compte, sans Docker et sans réseau. Les scénarios utilisent des données fictives. Conservez l’option `-Simulation` sur chacune des trois commandes de déploiement. Sur Mac ou Linux, utilisez Bash.

```bash
bash cloud/demarrer.sh -Simulation
bash cloud/mettre-a-jour.sh -Simulation
bash cloud/supprimer.sh -Simulation
pwsh -NoProfile -File ./scripts/test-fiabilite.ps1
```

Sous Windows, utilisez les commandes suivantes.

```powershell
.\cloud\demarrer.cmd -Simulation
.\cloud\mettre-a-jour.cmd -Simulation
.\cloud\supprimer.cmd -Simulation
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\test-fiabilite.ps1
```

Le [contrôle de fiabilité](../scripts/test-fiabilite.ps1) vérifie les lanceurs du système, les codes invités, le [presse-papiers simulé](../scripts/test-clipboard.ps1), le [canal du registre](../scripts/test-registry.ps1) et la suite `test-kapsule-offline.ps1 -Check Simulation`, dont [les scénarios de mise à jour](../scripts/test-k8s-update.ps1), les préfixes et le retrait du Secret après confirmation. Le [test du stockage](../scripts/test-caddy-storage.py) génère une paire TLS éphémère dans un répertoire temporaire, restaure une copie sur un nouveau pod simulé et vérifie l’absence de clés dans les sorties. Recherchez les messages `[OK]` et un code de sortie nul. Les simulations ne prouvent ni l’accès au compte, ni l’obtention des certificats, ni la continuité du direct.

Pour les vérifications **hors cluster avec Docker**, prévoyez le téléchargement des images, schémas et paquets Helm. Le contrôle Terraform exige le fournisseur Linux déjà installé dans `infra-kapsule/.terraform/providers`. Si le cache manque, initialisez le module une fois avec la première commande. Cette initialisation utilise le réseau pour récupérer le fournisseur.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\terraform-scaleway.ps1 -Module kapsule init
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\test-kapsule-offline.ps1 -Check All
```

Pour isoler un contrôle, remplacez `All` par `Helm`, `Manifests`, `MediaMTX` ou `Terraform`. Relevez les ressources ignorées faute de schéma. Consultez [l’état du projet](AVANCEMENT.md) pour identifier les fonctions à vérifier en conditions réelles. En cas d’échec, suivez le [guide de dépannage](DEPANNAGE.md).
