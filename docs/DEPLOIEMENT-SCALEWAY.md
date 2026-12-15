# Variante Scaleway sur machine virtuelle DEV1-M

[Retour au README](../README.md) · [État des validations](AVANCEMENT.md) · [Reprise du projet](REPRENDRE-LE-PROJET.md)

Cette variante correspond aux pages 11 à 18 du support « Infra 2 – Scaleway ».
Une machine virtuelle (VM) héberge le site, le relais vidéo et le serveur HTTPS.
Pour une séance avec code invité, suivez le [guide Kapsule](GUIDE-SEANCE.md).
Les commandes de démarrage et de fin de séance Kapsule **ne gèrent pas cette VM**.

## Préparer le poste et les accès (page 12)

Utilisez PowerShell sous Windows depuis la racine du dépôt. Prévoyez le temps de supprimer les ressources facturées, même en cas d’essai interrompu.

- Démarrez Docker Desktop en mode conteneurs Linux. Le [script Terraform](../scripts/terraform-scaleway.ps1) exécute Terraform dans un conteneur pour éviter les blocages du fournisseur natif sous Windows.
- Vérifiez la présence d’OpenSSH pour les connexions distantes et de `tar.exe` pour l’archive des sources.
- Préparez le [poste de diffusion](INSTALLATION-PROF.md) avec le kit de développement .NET indiqué dans [global.json](../global.json), League of Legends (LoL) et OBS Studio.
- Vérifiez le projet, l’organisation, les droits de gestion des instances, des adresses IP et des groupes de sécurité. Vérifiez le quota et la disponibilité d’un DEV1-M dans votre zone.
- Utilisez une clé API Scaleway limitée au projet et à la durée du test.
- Préparez une [clé de développement Riot](https://developer.riotgames.com/) le jour même. Elle expire après 24 h.

Si vous n’avez pas de paire de clés SSH dédiée dans `.tools\ssh`, créez-la avec une phrase de passe. Ne remplacez aucune clé existante.

```powershell
New-Item -ItemType Directory -Force -Path .tools\ssh
ssh-keygen -t ed25519 -f .tools\ssh\lol-watch
```

Copiez [terraform.tfvars.example](../infra/scaleway/terraform.tfvars.example) en `infra\scaleway\terraform.tfvars`. Remplacez les exemples, sans y inscrire de secret.

| Champ | Valeur à renseigner |
| --- | --- |
| `project_id`, `organization_id` | Identifiants de votre projet et de votre organisation |
| `team_id` | Nom unique de 3 à 24 lettres minuscules, chiffres ou tirets, sans tiret au début ni à la fin |
| `zone` | Zone autorisée, par exemple `fr-par-1` |
| `admin_cidr` | IPv4 publique de sortie du poste d’administration suivie de `/32`, par exemple `192.0.2.10/32`. Utilisez l’adresse publique, même en Wi-Fi. |
| `ssh_public_key_path` | Conservez `../../.tools/ssh/lol-watch.pub`. Le script monte cette clé publique dans le conteneur Terraform. |

## Comprendre le plan (page 13)

Le [module VM](../infra/scaleway/main.tf) crée trois ressources.

| Ressource | Rôle |
| --- | --- |
| `scaleway_instance_ip` | Fournit une IPv4 publique routée. |
| `scaleway_instance_security_group` | Refuse les entrées par défaut. Autorise SSH sur TCP 22 depuis `admin_cidr`, TCP 80, 443 et 8189 et UDP 8189. |
| `scaleway_instance_server` | Impose DEV1-M, image `ubuntu_noble` et disque local `l_ssd` de 40 Go supprimé avec la VM. |

[cloud-init](../infra/scaleway/cloud-init.yaml), le mécanisme de configuration au premier démarrage, installe la clé publique du compte `deployer`, Docker et Compose v2.
Il extrait l’archive des sources dans `/opt/lol-watch` et prépare le service `lol-watch.service` pour les prochains démarrages.
Cette installation remplace le transfert manuel des sources par copie sécurisée (SCP) décrit dans le cours.

[Caddy](../deploy/Caddyfile) sert le site et la négociation vidéo en HTTPS sur `app.IP.sslip.io` et `video.IP.sslip.io`.
**Conservez les points de la variante VM.** Kapsule utilise des tirets.
L’agent refuse d’envoyer le flux et sa clé vers un serveur public en HTTP.
Les ports HTTP 5080 et 8889 restent locaux à la VM. Le média WebRTC passe directement par 8189 en UDP ou TCP.
[Compose](../compose.yaml) conserve les sessions dans un volume sur la VM. Un redémarrage du site marque les sessions actives en échec.

## Créer la VM (page 14)

Préparez l’archive, initialisez Terraform et vérifiez le module.
Pour un contrôle sans compte cloud, arrêtez-vous avant le plan.
Les [six tests](../infra/scaleway/tests/security.tftest.hcl) simulent le fournisseur. Les téléchargements initiaux peuvent nécessiter Internet.

```powershell
.\scripts\package-cloud.ps1
.\scripts\terraform-scaleway.ps1 init
.\scripts\terraform-scaleway.ps1 fmt -check
.\scripts\terraform-scaleway.ps1 validate
.\scripts\terraform-scaleway.ps1 test
```

Pour le déploiement réel, saisissez les clés Scaleway uniquement dans les invites masquées des étapes de plan et d’application.
Le script les transmet à Terraform par l’entrée standard du conteneur.

```powershell
.\scripts\terraform-scaleway.ps1 plan -out=creation.tfplan
```

Sur un projet neuf, attendez `3 to add, 0 to change, 0 to destroy`.
Vérifiez le projet, la zone, le préfixe `lol-watch-` suivi de votre équipe et les règles réseau.
En cas de doute, n’appliquez pas le plan.
Le script exige un fichier de plan pour l’application. La relecture vous revient.

```powershell
.\scripts\terraform-scaleway.ps1 apply creation.tfplan
.\scripts\terraform-scaleway.ps1 output
```

Relevez [les sorties](../infra/scaleway/outputs.tf) `public_ip`, `web_url` et `mediamtx_base_url`.
Dans les commandes suivantes, remplacez `IP` par `public_ip` et `WEB_URL` par l’adresse HTTPS complète de `web_url`.

## Démarrer le site et le relais (pages 15 et 16)

Vérifiez l’empreinte SSH de la VM avant de l’accepter à la première connexion. Attendez la fin de cloud-init (`status: done`).

```powershell
ssh -i .tools\ssh\lol-watch deployer@IP sudo cloud-init status --wait
```

Si l’empreinte a changé, arrêtez-vous et contrôlez l’identité de la VM.
Uniquement si vous avez confirmé la réattribution de l’IP d’une ancienne VM, retirez l’ancienne entrée puis recommencez la connexion.

```powershell
ssh-keygen -R IP
```

Générez trois jetons aléatoires distincts dans un gestionnaire de mots de passe, par exemple KeePassXC.
Utilisez entre 16 et 256 caractères parmi les lettres de A à Z et de a à z, les chiffres, les tirets et `_`.
Désactivez l’historique du presse-papiers et évitez toute capture contenant des accès.
En cas d’exposition, révoquez la clé concernée ou remplacez le jeton sur le serveur et les postes.

```powershell
.\scripts\configure-cloud.ps1 -HostAddress IP
```

Saisissez, dans l’ordre, la clé Riot, le jeton admin, le jeton agent et le jeton de publication. Les mêmes contraintes de format s’appliquent aux quatre valeurs.
Le [script de configuration](../scripts/configure-cloud.ps1) exige une empreinte déjà acceptée.
Il transmet les quatre valeurs par SSH, vérifie le fichier temporaire, remplace `/opt/lol-watch/.env.secrets` avec des droits `600` et redémarre le service.
Compose injecte les valeurs dans l’environnement du conteneur web. Gardez les accès à la VM et à Docker confidentiels.

Pour renouveler la clé Riot, arrêtez les observations puis relancez cette configuration avec les quatre valeurs.
Les secrets applicatifs ne passent pas par Terraform.
Protégez tout de même les plans et le fichier d’état (`state`), qui contiennent notamment les données d’initialisation et les sources empaquetées.

## Contrôler et regarder une partie (pages 16 et 17)

Vérifiez les services `web`, `mediamtx` et `caddy`.

```powershell
ssh -i .tools\ssh\lol-watch deployer@IP "cd /opt/lol-watch && docker compose --env-file .env.public --env-file .env.secrets -f compose.yaml -f compose.https.yaml ps"
```

1. Vérifiez le certificat HTTPS et la réponse HTTP 200 sur `/health` à l’adresse du site.
2. Connectez-vous sur le site avec le jeton admin. Refusez son enregistrement par le navigateur.
3. Ouvrez LoL à l’accueil et activez le serveur WebSocket authentifié d’OBS. Connectez l’agent dans un deuxième terminal.

   ```powershell
   .\dev\agent.cmd --server WEB_URL
   ```

4. Saisissez les jetons agent et publication aux invites masquées. Le mot de passe OBS vient de sa configuration locale.
5. Sur le site, attendez que le poste apparaisse. Indiquez le Riot ID d’un ami en partie sur le serveur Europe de l’Ouest (EUW) et cliquez sur **Observer**.
6. Attendez **Diffusion en cours** puis scannez le QR en 4G ou 5G. Vérifiez l’image et le son. La [configuration HTTPS](../compose.https.yaml) dirige le QR vers le lecteur du site.
7. Cliquez sur **Arrêter**. Vérifiez la fin de la diffusion OBS, la fermeture du spectateur et l’état **Terminée**. Déconnectez l’agent ensuite.

Refaites le plan sans changer la configuration. Attendez `No changes`.
Pour reproduire la démonstration du cours, conservez la référence du dépôt, l’adresse du site et des preuves de lecture mobile et du second plan. Masquez les accès et les liens de session.

```powershell
.\scripts\terraform-scaleway.ps1 plan
```

En cas d’erreur, vérifiez les deux noms HTTPS, le port 8189 et les [contrôles du poste](DEPANNAGE.md).
Consultez les journaux du service sans les diffuser bruts.

```powershell
ssh -i .tools\ssh\lol-watch deployer@IP sudo systemctl status lol-watch
ssh -i .tools\ssh\lol-watch deployer@IP sudo journalctl -u lol-watch -n 100 --no-pager
ssh -i .tools\ssh\lol-watch deployer@IP "cd /opt/lol-watch && docker compose --env-file .env.public --env-file .env.secrets -f compose.yaml -f compose.https.yaml logs --tail=50"
```

## Supprimer les ressources (page 18)

Utilisez le même répertoire Terraform. Conservez l’archive, la clé publique et le fichier d’état jusqu’à la fin du nettoyage.

```powershell
.\scripts\terraform-scaleway.ps1 plan -destroy -out=suppression.tfplan
```

Relisez le plan. Après une création complète, attendez `0 to add, 0 to change, 3 to destroy`.
En cas de création partielle, rapprochez chaque ressource du plan de votre inventaire.
Vérifiez qu’aucune ressource d’une autre équipe ne figure dans le plan.

```powershell
.\scripts\terraform-scaleway.ps1 apply suppression.tfplan
.\scripts\terraform-scaleway.ps1 state list
```

Vérifiez la liste vide et l’absence de VM, disque, groupe de sécurité et IP de ce déploiement dans la console Scaleway.
Contrôlez aussi les éventuels volumes et clés SSH créés à la main, puis la facturation.
Supprimez les deux plans locaux, conservez le code et le fichier de verrouillage Terraform. Révoquez la clé API dédiée une fois les contrôles terminés.

## Séance du 4 décembre 2026 — TP réalisé

Le compte du cours ne permettait ni la création de clé SSH gérée (`create ssh_key`), ni le volume Block Storage du support (`write volume`).
Après la suppression des deux premières ressources, l’équipe a utilisé cloud-init pour la clé et un disque local de 40 Go à la place du volume SBS de 20 Go. L’enseignant a validé cette adaptation.

L’enseignant a relu et validé le plan. Terraform a créé trois ressources. Après cloud-init et l’envoi des secrets, le site a répondu 200 sur `/health`.
L’enseignant a confirmé la lecture mobile par QR. L’agent a confirmé l’arrêt (`stop acceptée`).
Le second plan a donné `No changes`. Les trois ressources ont été détruites, l’état vérifié vide, les plans retirés et l’ancienne empreinte SSH supprimée.

Les contrôles avec de fausses valeurs ont vérifié le transport des clés et leur absence de la configuration du conteneur Terraform.
Sur Ubuntu 24.04, le script distant a conservé le fichier valide avec les droits `600` et rejeté une valeur incorrecte ou une ligne en trop.
Ces essais ne garantissent ni les droits d’un autre compte, ni les certificats, ni la lecture sur un autre réseau.
