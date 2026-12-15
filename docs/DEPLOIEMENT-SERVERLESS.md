# Variante Scaleway Serverless pour le site et l’API

[Retour au README](../README.md) · [État des validations](AVANCEMENT.md) · [Reprise du projet](REPRENDRE-LE-PROJET.md)

Utilisez cette variante pour étudier le déploiement du site en deux étapes.
**Le module ne crée aucun relais vidéo.** Pour regarder une partie sur téléphone, choisissez [Kapsule](GUIDE-SEANCE.md) ou la [VM du cours](DEPLOIEMENT-SCALEWAY.md).
Les scripts de séance Kapsule ne créent ni ne suppriment les ressources de cette variante.

## Ce que déploie Terraform

Le [module Serverless](../infra/scaleway-serverless/main.tf) gère les deux phases dans un même fichier d’état local (`state`).
Relisez chaque plan complet avant de l’appliquer.

| Phase | Réglage | Ressources |
| --- | --- | --- |
| 1 | `deploy_web = false` | Un registre privé pour les images et un espace de noms Serverless pour les conteneurs. Les deux portent le nom `lol-watch-` suivi de votre équipe. |
| 2 | `deploy_web = true` | Après publication de l’image, un conteneur `lol-watch-web`. Il écoute sur le port 8080 derrière une adresse publique HTTPS par défaut. |

Le [fichier de sessions](../src/LoLWatch.Web/Sessions/FileSessionBackend.cs) se trouve sur le disque éphémère d’une seule instance (`max_scale = 1`).
Le réglage par défaut `min_scale = 1` évite la mise en veille. La valeur `0` permet la mise en veille, avec risque de perte des données.
Si le fichier survit à un redémarrage, les sessions actives qu’il contient passent en échec.

Avec `container_privacy = "public"`, le site est accessible et les routes d’administration et d’agent exigent leurs jetons respectifs.
Le mode `private` requiert aussi un jeton d’accès Scaleway (`X-Auth-Token`) que le site et l’agent ne fournissent pas.

### Limite vidéo

Le conteneur web expose le service HTTP. Le flux WebRTC du projet nécessite un relais MediaMTX et le port média 8189 en UDP ou TCP.
Sans `media_url`, le [site](../src/LoLWatch.Web/WebSettings.cs) utilise par défaut le relais de la machine locale, port 8889.
Sur un téléphone, cette adresse désigne le téléphone lui-même.

Pour raccorder un relais hébergé séparément, indiquez son origine HTTPS dans `media_url`, sans chemin ni barre finale.
Adaptez aussi l’authentification du relais. L’adresse `web:8080` de la [configuration MediaMTX](../deploy/mediamtx.yml) est interne à Compose.
Le relais doit pouvoir joindre `/api/media/auth` sur le site en HTTPS. Un serveur TURN, qui aide les appareils à échanger les flux WebRTC, ne fournit pas ce service de publication.
Le module ne définit pas `PLAYER_PUBLIC_URL`. Le QR pointe donc directement vers le relais.

## 1. Préparer l’environnement

Utilisez PowerShell sous Windows depuis la racine du dépôt. Démarrez Docker Desktop en mode conteneurs Linux.
Le [script Terraform](../scripts/terraform-scaleway.ps1) exécute Terraform dans Docker et recueille les clés Scaleway aux invites masquées pour chaque plan et chaque application.

- Vérifiez votre projet, les droits et quotas du registre et de Serverless Containers dans la région choisie.
- Préparez une clé API Scaleway limitée au projet et à la durée de l’essai.
- Copiez [terraform.tfvars.example](../infra/scaleway-serverless/terraform.tfvars.example) en `infra\scaleway-serverless\terraform.tfvars`.
- Remplacez `project_id` par votre identifiant de projet et `team_id` par un nom d’équipe unique. Utilisez 3 à 24 lettres minuscules, chiffres ou tirets, sans tiret au début ni à la fin.
- Choisissez `region` parmi `fr-par`, `nl-ams` et `pl-waw`. Conservez `deploy_web = false` pour la première phase.
- Laissez `media_url` en commentaire pour l’essai du site seul.
- Gardez une étiquette d’image explicite (`image_tag`, par défaut `tp-serverless`). La valeur `latest` est refusée.

**Gardez les plans et les états confidentiels.** En phase 2, le script transmet les secrets applicatifs à Terraform par `TF_VAR_app_secrets`.
Le marquage `sensitive` masque leur affichage. Les plans binaires, l’état et ses sauvegardes peuvent les contenir en clair.
Ne les partagez pas. Conservez uniquement des relevés expurgés pour les preuves.

## 2. Créer le registre et l’espace de noms

Initialisez le module. Les [huit tests](../infra/scaleway-serverless/tests/serverless.tftest.hcl) utilisent un fournisseur simulé.
Vous pouvez vous arrêter après ces vérifications sans créer de ressource. L’installation des outils peut nécessiter Internet.

```powershell
.\scripts\terraform-scaleway.ps1 -Module serverless init
.\scripts\terraform-scaleway.ps1 -Module serverless fmt -check
.\scripts\terraform-scaleway.ps1 -Module serverless validate
.\scripts\terraform-scaleway.ps1 -Module serverless test
```

Pour une création réelle, préparez le premier plan.

```powershell
.\scripts\terraform-scaleway.ps1 -Module serverless plan -out=phase1.tfplan
```

Attendez `2 to add, 0 to change, 0 to destroy` sur un projet neuf.
Vérifiez les deux noms, la région et le projet avant d’appliquer.

```powershell
.\scripts\terraform-scaleway.ps1 -Module serverless apply phase1.tfplan
.\scripts\terraform-scaleway.ps1 -Module serverless output
```

## 3. Publier l’image du site

Relevez [les sorties](../infra/scaleway-serverless/outputs.tf) `registry_endpoint` et `image`.
Vérifiez que le registre appartient au projet prévu.
Remplacez `REGISTRE` par le nom d’hôte seul avant le premier `/` de `registry_endpoint`, par exemple `rg.fr-par.scw.cloud`.
Remplacez `IMAGE` par la référence complète de la sortie `image`, y compris le chemin et l’étiquette.

Construisez l’image depuis le dépôt. Saisissez la clé secrète Scaleway à l’invite de connexion Docker.
Déconnectez-vous après l’envoi, même en cas d’échec.

```powershell
docker build -t IMAGE .
docker login REGISTRE -u nologin
docker push IMAGE
docker logout REGISTRE
```

Relevez l’empreinte de l’image publiée (`digest`). Passez à la phase suivante uniquement si l’envoi a réussi.

## 4. Créer le conteneur web

Passez à `deploy_web = true` dans le même `terraform.tfvars`.
Préparez une [clé de développement Riot](https://developer.riotgames.com/) valable 24 h et trois jetons aléatoires différents.
Pour les trois jetons, utilisez 16 à 256 caractères parmi les lettres de A à Z et de a à z, les chiffres, les tirets et `_`.
Le web exige le jeton de publication même sans relais.

```powershell
.\scripts\terraform-scaleway.ps1 -Module serverless -WithAppSecrets plan -out=phase2.tfplan
```

Aux invites, fournissez les accès Scaleway puis la clé Riot, le jeton admin, le jeton agent et le jeton de publication.
Attendez `1 to add, 0 to change, 0 to destroy`. Vérifiez la référence de l’image avant d’appliquer.

```powershell
.\scripts\terraform-scaleway.ps1 -Module serverless apply phase2.tfplan
.\scripts\terraform-scaleway.ps1 -Module serverless output
```

## 5. Contrôler le site

Ouvrez `web_url` en HTTPS. Vérifiez la réponse HTTP 200 sur `/health` et connectez-vous au site avec le jeton admin.
Pour contrôler la présence d’un [poste de diffusion](INSTALLATION-PROF.md), ouvrez LoL et OBS puis remplacez `WEB_URL` par la valeur de `web_url`.

```powershell
.\dev\agent.cmd --server WEB_URL
```

Saisissez les jetons agent et publication. Vérifiez que le poste apparaît dans **Postes connectés**.
Sans relais, arrêtez l’essai à cette étape. Une observation peut ouvrir le jeu puis échouer au démarrage vidéo.
Avec un relais configuré, observez un ami en partie sur le serveur Europe de l’Ouest (EUW). Attendez **Diffusion en cours**, scannez le QR en réseau mobile, vérifiez l’image et le son puis cliquez sur **Arrêter**.

Refaites le plan avec les mêmes secrets. Vérifiez que Terraform annonce `No changes`.

```powershell
.\scripts\terraform-scaleway.ps1 -Module serverless -WithAppSecrets plan
```

## 6. Supprimer les ressources, même après un échec

Gardez le fichier d’état et les paramètres de la dernière phase.
Si `deploy_web` est encore à `false`, retirez `-WithAppSecrets` de la commande de plan.

```powershell
.\scripts\terraform-scaleway.ps1 -Module serverless -WithAppSecrets plan -destroy -out=destroy.tfplan
```

Vérifiez le projet et les noms avant de continuer.
Attendez trois suppressions après la phase 2 complète, deux après la phase 1 complète.
Pour une création partielle, vérifiez chaque ressource. Ne touchez pas aux autres équipes.

```powershell
.\scripts\terraform-scaleway.ps1 -Module serverless apply destroy.tfplan
.\scripts\terraform-scaleway.ps1 -Module serverless state list
```

Vérifiez la liste vide et l’absence du conteneur, de l’espace de noms, du registre et des images dans la console Scaleway.
Contrôlez aussi tout relais distinct et la facturation.
Une fois le nettoyage confirmé, retirez les plans locaux et les sauvegardes contenant des secrets. Révoquez la clé API dédiée.

## Archives des séances Serverless

### 1er décembre 2026

L’équipe a créé le registre et l’espace de noms dans la console en `fr-par`.
Elle a publié `lol-watch-web:tp-serverless` (empreinte abrégée `sha256:936e6f37cc0b…30dad5`).
Le plan du conteneur prévoyait une création. L’équipe ne l’a pas appliqué.

L’équipe a importé les deux espaces de noms dans un état dédié puis les a supprimés à 16 h 36, avant la limite de 17 h.
L’image a disparu avec le registre. L’état était vide. Le module versionné remplace les scripts de cet essai.

### 4 décembre 2026

Terraform a créé deux ressources, puis le conteneur après publication de la même image.
Le site a répondu 200 sur `/health`.
L’équipe a testé la connexion admin, la recherche Riot, la création de session, le lancement du spectateur et la réception de l’arrêt.
Le QR ciblait le port 8889 local, sans relais distant.

L’équipe a ajusté `memory_limit_bytes` à `536000000` pour tenir compte de l’arrondi du fournisseur.
Le plan de contrôle a ensuite donné `No changes`.
Terraform a supprimé les trois ressources. L’équipe a vérifié l’état vide, retiré les plans et la sauvegarde sensible, puis fermé la connexion Docker.
