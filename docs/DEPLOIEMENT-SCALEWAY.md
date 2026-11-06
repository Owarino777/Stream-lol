# Déploiement Scaleway — page 11 du PDF

État au 6 novembre 2026. Ce guide décrit la préparation actuelle dans `infra/scaleway` ; aucun déploiement cloud réel n'a encore été effectué. Voir [l'avancement](AVANCEMENT.md) et [le changelog](../CHANGELOG.md).

L'utilisateur a reçu une invitation à une organisation ou un projet de l'école. Utiliser le périmètre attribué, vérifier les permissions et les ressources déjà présentes avant toute création. La préparation locale ne crée ni compte ni ressources cloud.

## Alignement au nouveau support avant le déploiement

Les pages 12–18 de `Infra 2 - Scaleway.pdf` précisent la page 11 du premier support. Les fichiers sont maintenant préparés pour ces éléments ; les valeurs réelles et les droits doivent être confirmés avant les commandes de création :

| Point | Configuration actuelle | Attente du TP ou vérification restante |
| --- | --- | --- |
| Équipe et zone | Identifiant d'équipe et zone obligatoires, sans valeur implicite ; noms et tags associés | Confirmer le projet, l'équipe et la zone attribués avant le plan réel. |
| Machine | DEV1-M, toute autre valeur refusée | Consigne de l'enseignant appliquée ; vérifier droits et disponibilité dans la zone. |
| Disque | SBS 20 Go, 5 000 IOPS, delete_on_termination = true | Paramètres explicites et couverts par les tests du plan simulé. |
| Clé SSH | Chemin .pub validé, ressource scaleway_iam_ssh_key dédiée au projet et clé transmise à cloud-init | Créer la clé de l'équipe ; aucune clé privée ni clé d'une autre équipe dans ce state. |
| Initialisation | Fichier cloud-init.yaml séparé, rendu par templatefile | Rendu YAML vérifié localement ; exécution sur la VM encore à tester. |
| Outputs | public_ip, web_url, mediamtx_base_url ; anciens noms application_url et media_url conservés | Les URLs HTTPS ne seront connues qu'après création de l'IP publique. |
| Chemins | infra/scaleway et /opt/lol-watch | Le support illustre lol-scaleway et /opt/lol ; conserver des chemins cohérents entre les fichiers et la procédure retenue. |
| Exposition | Caddy HTTPS, 80/443 et média 8189 TCP/UDP | Le support illustre HTTP public 80/8889 et UDP 8189. Notre agent exige HTTPS pour un serveur ou un relais public : traiter ces différences ensemble. |

Les écarts de chemins et le choix HTTPS sont documentés : ils ne sont pas une preuve de fonctionnement cloud. Ne pas exécuter apply avant confirmation du périmètre, des coûts et relecture d'un plan réel dans le projet de l'équipe.

## Limites sur le compte partagé de l'enseignant

Les messages de l'enseignant confirment DEV1-M et la suppression des ressources à la fin. Le module décrit quatre ressources : une clé SSH IAM d'équipe, une IPv4, un groupe de sécurité et une seule VM avec son disque racine. Il n'ajoute ni GPU ni pool de machines. La variable instance_type est limitée à DEV1-M. Le disque n'est pas exposé comme une taille libre dans les variables. Le projet est explicite sur les ressources ; l'organisation, l'équipe et la zone n'ont pas de valeur par défaut. Les tests refusent notamment un autre type de VM, une équipe vide, une zone invalide et un chemin ne désignant pas une clé publique.

Ces protections locales ne remplacent ni les permissions de l'organisation ni la relecture du plan. Les ressources d'autres projets, du projet default ou d'autres équipes ne doivent pas être importées dans ce state pour les supprimer. Avant apply, vérifier le Project ID attribué, les noms `lol-watch-EQUIPE`, le nombre de créations et les éventuels remplacements ou suppressions. La suppression demandée en fin de TP sera préparée dans un plan distinct puis vérifiée dans la console ; aucun minuteur ni destruction automatique n'est ajouté.

## Ressources prévues dans la préparation actuelle

- Une clé publique SSH IAM nommée pour l'équipe et rattachée au projet choisi.
- Une VM Linux `DEV1-M`, Ubuntu 24.04 (`ubuntu_noble`), dans la zone explicitement confirmée pour l'équipe.
- Un disque racine SBS de 20 Go, 5 000 IOPS, supprimé avec la VM lors de la destruction Terraform.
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
- `organization_id` par l'UUID de l'organisation de l'enseignant ;
- `team_id` par l'identifiant d'équipe confirmé, de 3 à 24 lettres minuscules, chiffres ou tirets ;
- `zone` par la zone confirmée, par exemple `fr-par-1` uniquement si elle est bien attribuée à l'équipe ;
- `admin_cidr` par l'IPv4 **publique** du poste suivie de `/32` — l'IP Wi-Fi `10.x.x.x` n'est pas cette adresse publique ;
- `ssh_public_key_path` par le chemin du fichier `.pub`, par exemple `../../.tools/ssh/lol-watch.pub` depuis ce dossier Terraform.

Le chemin de clé remplace l'ancienne variable ssh_public_key contenant le texte de la clé. Un ancien terraform.tfvars local doit être adapté : la nouvelle zone est également obligatoire. Les fixtures sous tests/fixtures servent uniquement aux tests, pas à la connexion de l'équipe.

## 2. Préparer l'archive et le plan

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package-cloud.ps1
cd infra\scaleway
..\..\.tools\terraform\terraform.exe init
..\..\.tools\terraform\terraform.exe validate
```

Sur une autre machine, installer [Terraform](https://developer.hashicorp.com/terraform/install) et remplacer le chemin local par `terraform`. Les versions du provider et son lockfile sont versionnés.

Préparer les quatre valeurs du cours dans l'environnement de la session PowerShell : `SCW_ACCESS_KEY`, `SCW_SECRET_KEY`, `SCW_DEFAULT_PROJECT_ID` et `SCW_DEFAULT_ORGANIZATION_ID`. Les clés se saisissent par un mécanisme masqué ou un gestionnaire de secrets. Vérifier que le project_id fourni à Terraform correspond au projet de l'école sélectionné. Ne pas inscrire les clés dans les fichiers `.tf`, `.tfvars`, une commande conservée dans l'historique ou une conversation.

```powershell
..\..\.tools\terraform\terraform.exe plan -out=plan.tfplan
```

Relire les créations et les règles d'accès, puis appliquer ce plan uniquement lorsque le compte, le coût et les ressources prévues conviennent :

```powershell
..\..\.tools\terraform\terraform.exe apply plan.tfplan
..\..\.tools\terraform\terraform.exe output
```

Le state et le plan ne vont pas dans Git. Les clés applicatives sont transmises séparément, sans passer par Terraform ni cloud-init. Conserver néanmoins le state dans un emplacement privé ; il contient les références réelles des ressources.

Le script d'archive exclut bin, obj, data et les fichiers .env locaux. Régénérer l'archive après une modification du code ; ne pas transférer le dossier de sessions du PC dans les sources de la VM.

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
7. Relancer un vrai `terraform plan` et conserver son résultat `No changes`, ainsi que les preuves de lecture et les configurations. Le test avec provider simulé ne remplace pas ce contrôle de dérive réelle.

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

Le nouveau support demande de supprimer les ressources du TP en fin de séance, après démonstration. Sauvegarder les données utiles et faire relire les noms de l'équipe dans le plan de destruction ; ces commandes sont une procédure et n'ont pas été exécutées pendant la mise à jour de cette documentation :

```powershell
terraform plan -destroy -out=suppression.tfplan
terraform apply suppression.tfplan
terraform state list
```

La destruction supprime les ressources gérées, y compris la VM et ses données locales. `terraform state list` doit être vide à la fin. Garder le state jusqu'à la fin de cette opération et vérifier dans la console Scaleway la suppression des VM, disques, IP et accès créés pour l'équipe, sans supprimer les ressources d'autres groupes. Le code, le lockfile, cloud-init et Compose doivent permettre la reconstruction.

## Vérifications sans compte cloud

```powershell
terraform fmt -check
terraform validate
terraform test
```

Les tests Terraform utilisent un provider simulé : ils vérifient les règles réseau et le plan sans créer de ressource réelle. Ils ne prouvent pas la disponibilité du type de VM, de l'image, des certificats ou le fonctionnement de la vidéo dans les réseaux visés.

Dernier résultat le 6 novembre 2026 : configuration valide, formatage vérifié et 6 tests simulés réussis, dont refus d'une taille non autorisée, vérification du disque supprimable, zone explicite et chemin de clé publique. Le rendu cloud-init a été décodé comme YAML avec des valeurs factices, sans secret applicatif. Aucun appel de création cloud n'a été exécuté. Le projet de l'équipe reste à identifier dans la console.
