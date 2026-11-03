# Déploiement Scaleway — page 11 du PDF

L'infrastructure est décrite dans `infra/scaleway`. Aucun compte ni ressource cloud n'est créé par la préparation locale. Un déploiement réel nécessite un compte Scaleway avec facturation/crédits, un projet et des permissions adaptées sur les Instances et leurs adresses IP.

## Ressources prévues

- Une VM Linux `DEV1-S`, Ubuntu 24.04 (`ubuntu_noble`), à Paris `fr-par-1`.
- Une adresse IPv4 réservée et un groupe de sécurité avec refus entrant par défaut.
- SSH TCP 22 limité à l'IPv4 publique administrateur en `/32`.
- HTTP/HTTPS TCP 80/443 et média WebRTC TCP/UDP 8189.
- Docker, Compose et un service systemd installés par cloud-init.
- Web + MediaMTX, avec Caddy devant eux pour HTTPS.

Vérifier la disponibilité de cette image/type et le [prix actuel des Instances Scaleway](https://www.scaleway.com/en/pricing/virtual-instances/) avant d'appliquer le plan. La VM, l'IP et les ressources conservées peuvent être facturées ; arrêter une VM ne supprime pas nécessairement tous les coûts.

Sans domaine propre, Terraform construit `app.IP_PUBLIQUE.sslip.io` et `video.IP_PUBLIQUE.sslip.io`. Ce [DNS public](https://sslip.io/) résout l'IP contenue dans le nom. Caddy demande un certificat public. Cela dépend de la disponibilité du DNS et des quotas de l'autorité de certification ; le déploiement réel vérifiera ces conditions. Cette adresse peut être remplacée par un domaine propre ensuite.

## 1. Préparer une clé SSH

Créer une clé de projet si aucune clé adaptée n'existe, depuis le dossier racine :

```powershell
New-Item -ItemType Directory -Force .tools\ssh
ssh-keygen -t ed25519 -f .tools\ssh\lol-watch
```

Choisir une phrase de passe. Le fichier `.pub` est public ; le fichier sans extension est privé et reste local. `.tools` est exclu de Git et de l'archive de déploiement.

Copier `infra/scaleway/terraform.tfvars.example` vers `infra/scaleway/terraform.tfvars`, puis remplacer :

- `project_id` par l'UUID du projet Scaleway ;
- `admin_cidr` par l'IPv4 **publique** du poste suivie de `/32` — l'IP Wi-Fi `10.x.x.x` n'est pas cette adresse publique ;
- `ssh_public_key` par le contenu complet du fichier `.pub`.

## 2. Préparer l'archive et le plan

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package-cloud.ps1
cd infra\scaleway
..\..\.tools\terraform\terraform.exe init
..\..\.tools\terraform\terraform.exe validate
```

Sur une autre machine, installer [Terraform](https://developer.hashicorp.com/terraform/install) et remplacer le chemin local par `terraform`. Les versions du provider et son lockfile sont versionnés.

Configurer `SCW_ACCESS_KEY` et `SCW_SECRET_KEY` dans l'environnement du processus, au moyen d'une saisie masquée ou d'un gestionnaire de secrets. Ne pas inscrire ces valeurs dans les fichiers `.tf`, `.tfvars`, une commande conservée dans l'historique ou une conversation.

```powershell
..\..\.tools\terraform\terraform.exe plan -out=plan.tfplan
```

Relire les créations et les règles d'accès, puis appliquer ce plan uniquement lorsque le compte, le coût et les ressources prévues conviennent :

```powershell
..\..\.tools\terraform\terraform.exe apply plan.tfplan
..\..\.tools\terraform\terraform.exe output
```

Le state et le plan ne vont pas dans Git. Les clés applicatives sont transmises séparément, sans passer par Terraform ni cloud-init. Conserver néanmoins le state dans un emplacement privé ; il contient les références réelles des ressources.

## 3. Terminer l'initialisation de la VM

Attendre que cloud-init ait installé Docker et extrait les sources. Depuis la racine du projet, remplacer `IP_PUBLIQUE` dans les commandes suivantes :

```powershell
ssh -i .tools\ssh\lol-watch deployer@IP_PUBLIQUE sudo cloud-init status --wait
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\configure-cloud.ps1 -HostAddress IP_PUBLIQUE -IdentityFile .tools\ssh\lol-watch
```

Vérifier l'empreinte SSH du serveur à la première connexion. Le script demande la clé Riot et les trois clés d'accès, puis les envoie sur l'entrée standard SSH chiffrée. Il crée `/opt/lol-watch/.env.secrets` avec des droits restrictifs et démarre le service. Ces valeurs ne sont pas écrites sur le PC et n'apparaissent pas dans les arguments SSH.

Pour faciliter le transfert du fichier `.env`, les clés cloud doivent contenir 16 à 256 lettres/chiffres/tirets/underscores. Utiliser les mêmes clés pour le web, l'agent et la publication ; chaque rôle possède sa propre valeur.

Le service ne démarre pas tant que `.env.secrets` n'existe pas : il refuse ainsi de publier une administration sans secrets. Lors des redémarrages suivants, systemd relance Compose automatiquement.

## 4. Vérifier le parcours complet

1. Ouvrir l'URL `application_url` renvoyée par Terraform et vérifier le certificat HTTPS.
2. Sur le PC Windows, ouvrir LoL et OBS, puis lancer `agent.cmd --server URL_APPLICATION`.
3. Créer une observation depuis le web et attendre l'état Diffusion.
4. Scanner le QR code sur le téléphone **en 4G/5G**, vérifier image et son.
5. Ouvrir le lecteur mobile et tester l'installation de la PWA.
6. Tester Arrêter, puis un redémarrage de la VM et la reprise des services. Les observations interrompues ne doivent pas être relancées automatiquement.

Si la page s'ouvre mais que la vidéo ne passe pas, vérifier le port 8189 et les candidats ICE. Certains réseaux nécessitent un serveur TURN ; il n'est pas provisionné sans besoin observé.

## Diagnostic et mise à jour

```text
sudo systemctl status lol-watch
sudo journalctl -u lol-watch -n 100 --no-pager
cd /opt/lol-watch
docker compose --env-file .env.public --env-file .env.secrets -f compose.yaml -f compose.https.yaml logs --tail 100
```

La clé Riot de développement expire régulièrement : actualiser `.env.secrets` sur la VM, puis redémarrer le service. Pour mettre à jour le code, conserver une archive de la version précédente et une sauvegarde du volume de sessions, transférer les nouvelles sources puis relancer Compose avec `--build`. Mettre à jour les sources ne nécessite pas de recréer la VM.

## Nettoyage

Après la démonstration, sauvegarder les données utiles et relire le plan de destruction :

```powershell
terraform plan -destroy
terraform destroy
```

La destruction supprime les ressources gérées, y compris la VM et ses données locales. Garder le state jusqu'à la fin de cette opération et vérifier dans la console Scaleway qu'aucune ressource facturable non souhaitée ne reste.

## Vérifications sans compte cloud

```powershell
terraform fmt -check
terraform validate
terraform test
```

Les tests Terraform utilisent un provider simulé : ils vérifient les règles réseau et le plan sans créer de ressource réelle. Ils ne prouvent pas la disponibilité du type de VM, de l'image, des certificats ou le fonctionnement de la vidéo dans les réseaux visés.
