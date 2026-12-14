# Déploiement Scaleway — VM DEV1-M (pages 11 à 18 du PDF)

État au 14 décembre 2026 : **procédure principale**, appliquée avec succès le 4 décembre 2026 (voir la séance ci-dessous), ressources supprimées. Voir [l'avancement](AVANCEMENT.md). La variante [Serverless](DEPLOIEMENT-SERVERLESS.md) ne peut pas transporter la vidéo (pas de port 8189) : elle reste secondaire.

À montrer au professeur (page 11) : **dépôt, URL web, QR vidéo lu sur téléphone en 4G/5G, second plan sans changement**. Puis **suppression obligatoire** avant de quitter la séance (page 18). Ne jamais laisser une VM entre deux séances : le compte est partagé et facturé.

## Séance du 4 décembre 2026 — TP réalisé

| Étape | Résultat |
| --- | --- |
| Plan relu et validé par l'enseignant | `3 to add` (IP, groupe de sécurité, VM DEV1-M, disque local 40 Go). |
| `apply` | `3 added`, IP `51.15.232.241`. |
| cloud-init, secrets | `status: done` ; secrets transmis par `configure-cloud.ps1` (SSH). |
| Web | `https://app.51.15.232.241.sslip.io/health` = 200, certificat valide. |
| Vidéo | Session en Diffusion, QR lu sur téléphone (validé par l'enseignant) ; Arrêter : `stop acceptée`. |
| Second plan | **No changes.** |
| Suppression | `3 to destroy` relu, `3 destroyed`, `state list` vide ; plans effacés, empreinte SSH oubliée. |

Leçons : une seule session à la fois par poste (le client LoL n'observe qu'une partie) ; ne pas ouvrir le lien vidéo avant l'état Diffusion (le relais refuse la lecture et le navigateur affiche une fenêtre d'identification).

## Ce que crée le module `infra/scaleway`

| Ressource (page 13) | Configuration |
| --- | --- |
| `scaleway_instance_ip` | IPv4 publique routée |
| `scaleway_instance_security_group` | Entrée refusée par défaut ; SSH 22 depuis `admin_cidr` (/32) ; 80, 443, 8189 TCP ; 8189 UDP |
| `scaleway_instance_server` | DEV1-M imposé, `ubuntu_noble`, disque **local** `l_ssd` 40 Go, `delete_on_termination = true` |

Clé SSH : la clé **publique** `.tools/ssh/lol-watch.pub` est installée par cloud-init pour l'utilisateur `deployer`. Pas de ressource `scaleway_iam_ssh_key` : le 4 décembre, l'`apply` a échoué avec `insufficient permissions: create ssh_key` (les clés API du cours n'ont pas ce droit IAM).

`cloud-init.yaml` installe Docker et Compose v2, dépose les sources dans `/opt/lol-watch` et un service systemd qui lance Compose dès que les secrets sont présents. Outputs : `public_ip`, `web_url`, `mediamtx_base_url`.

**Disque local au lieu du SBS de la page 13** : le 4 décembre, l'`apply` a été refusé (`insufficient permissions: write volume`) faute de droit Block Storage ; l'enseignant a validé le disque local `l_ssd` (40 Go, inclus dans le prix du DEV1-M).

**Écart assumé avec le PDF** : le PDF publie `http://IP:80` et `http://IP:8889`. Ici, Caddy sert le web et MediaMTX en **HTTPS** (`app.IP.sslip.io`, `video.IP.sslip.io`), car l'agent refuse d'envoyer le flux et sa clé vers une adresse publique en HTTP. Le média WebRTC reste sur 8189 UDP/TCP. À expliquer lors de la démonstration. Autres écarts de forme : dossier `infra/scaleway` au lieu de `lol-scaleway`, `/opt/lol-watch` au lieu de `/opt/lol`, sources déposées par cloud-init au lieu de SCP.

## Où passent les clés

| Secret | Saisie | Transport | Stocké |
| --- | --- | --- | --- |
| Access/Secret key Scaleway | Invite masquée de `terraform-scaleway.ps1` | Entrée standard du conteneur Terraform | Nulle part (ni fichier, ni historique, ni `docker inspect`, ni state, ni plan) |
| Clé Riot + 3 jetons de l'application | Invite masquée de `configure-cloud.ps1` | Entrée standard SSH chiffrée | Uniquement sur la VM : `/opt/lol-watch/.env.secrets`, droits 600, détruit avec le disque |
| Jeton admin | Champ mot de passe de la page web | En-tête HTTPS | Mémoire de l'onglet seulement (refuser l'enregistrement proposé par le navigateur) |
| Jeton agent, mot de passe OBS, jeton de publication | Invites masquées de `agent.cmd` et configuration WebSocket locale d’OBS | HTTPS / WebSocket local | Le jeton de publication est effacé du profil OBS à l'arrêt du flux |
| Phrase de passe de la clé SSH | Invite de `ssh` | — | Nulle part |

Avec un module VM, **Terraform ne reçoit aucun secret applicatif** : le state et les plans ne contiennent que des identifiants (projet, organisation) et la clé SSH publique.

Conseils :

- Générer les trois jetons (16 caractères minimum, lettres, chiffres, `-`, `_`, tous différents) dans **KeePassXC** et les coller dans les invites ; KeePassXC vide le presse-papiers. Désactiver l'historique du presse-papiers Windows (Win+V) pendant la séance.
- Ne jamais taper une clé directement dans une commande, un fichier `.tfvars`, un chat ou une capture. En cas de doute, révoquer la clé et en créer une autre.
- Clé API Scaleway limitée au projet de l'école, avec date d'expiration ; la révoquer en fin de TP.
- Clé Riot de développement : valable 24 h, en générer une le jour même.

## 0. Prérequis (une fois)

- Docker Desktop démarré (Smart App Control bloque Terraform sous Windows : `scripts\terraform-scaleway.ps1` l'exécute dans Docker).
- Clé SSH d'équipe : `.tools\ssh\lol-watch` (privée, phrase de passe) et `.pub` — déjà créées.
- Clé API Scaleway valide dans le projet MyDigitalSchool, et droit de créer des Instances (sinon `apply` renverra 403 : demander au professeur).
- `infra\scaleway\terraform.tfvars` copié depuis `terraform.tfvars.example`, **identifiants seulement** :
  - `project_id` (MyDigitalSchool), `organization_id`, `team_id = "roman-malik"`, `zone = "fr-par-1"` ;
  - `admin_cidr` : IPv4 publique du PC suivie de `/32` (`Invoke-RestMethod https://api.ipify.org`), pas l'adresse Wi-Fi locale ;
  - `ssh_public_key_path = "../../.tools/ssh/lol-watch.pub"`.

## 1. Créer l'infrastructure (page 14)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package-cloud.ps1
.\scripts\terraform-scaleway.ps1 init
.\scripts\terraform-scaleway.ps1 fmt
.\scripts\terraform-scaleway.ps1 validate
.\scripts\terraform-scaleway.ps1 plan -out=creation.tfplan
```

Relire : **`Plan: 3 to add, 0 to change, 0 to destroy`**, noms `lol-watch-roman-malik`, projet MyDigitalSchool. Capture. Puis :

```powershell
.\scripts\terraform-scaleway.ps1 apply creation.tfplan
.\scripts\terraform-scaleway.ps1 output
```

Le script refuse `apply` sans plan relu et `destroy` direct : Terraform ne pose donc jamais de question sur l'entrée qui porte les clés.

## 2. Démarrer l'application (pages 15–16)

Première connexion (attend la fin de cloud-init et enregistre l'empreinte du serveur ; répondre `yes`) :

```powershell
ssh -i .tools\ssh\lol-watch deployer@IP_PUBLIQUE sudo cloud-init status --wait
```

Si l'IP a déjà servi à une ancienne VM : `ssh-keygen -R IP_PUBLIQUE` avant. Puis transmettre les secrets :

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\configure-cloud.ps1 -HostAddress IP_PUBLIQUE
```

Le script refuse de continuer si `ssh` devait encore poser une question (empreinte non acceptée) : aucune réponse ne peut être prise dans le flux des secrets. Sur la VM, le fichier n'est gardé que s'il contient exactement les quatre lignes attendues.

Contrôle sur la VM (page 17) :

```powershell
ssh -i .tools\ssh\lol-watch deployer@IP_PUBLIQUE "cd /opt/lol-watch && docker compose --env-file .env.public --env-file .env.secrets -f compose.yaml -f compose.https.yaml ps"
```

## 3. Tester (pages 16–17)

1. Ouvrir `web_url` (certificat HTTPS valide), se connecter avec le jeton admin.
2. LoL ouvert, WebSocket OBS activé avec authentification, lancer `agent.cmd --server WEB_URL` (jetons agent et publication en saisie masquée).
3. Créer une session, attendre Diffusion, **scanner le QR en 4G/5G** : image et son. Capture.
4. Tester Arrêter : OBS arrêté, spectateur fermé, session Terminée.
5. Preuve de non-dérive :

```powershell
.\scripts\terraform-scaleway.ps1 plan
```

Attendu : **`No changes.`** Capture.

En cas d'échec vidéo : port 8189, journaux (`docker compose ... logs --tail=50`), réseau mobile bloquant l'UDP (le TCP 8189 est aussi ouvert).

## 4. Supprimer (page 18, obligatoire)

```powershell
.\scripts\terraform-scaleway.ps1 plan -destroy -out=suppression.tfplan
```

Relire : **`0 to add, 0 to change, 3 to destroy`**, uniquement `lol-watch-roman-malik`. Puis :

```powershell
.\scripts\terraform-scaleway.ps1 apply suppression.tfplan
.\scripts\terraform-scaleway.ps1 state list
```

Attendu : liste vide. Vérifier dans la console (Instances, Block Storage, IP, IAM > clés SSH) que tout a disparu, sans toucher aux ressources des autres équipes. Supprimer ensuite `creation.tfplan` et `suppression.tfplan` ; garder le code, le lockfile et les captures (fichiers `.tfstate*` et `.tfplan` exclus de Git).

## Vérifications sans compte cloud

```powershell
.\scripts\terraform-scaleway.ps1 fmt -check
.\scripts\terraform-scaleway.ps1 validate
.\scripts\terraform-scaleway.ps1 test
```

Résultat du 4 décembre 2026 : formatage, validation et **6 tests** à provider simulé réussis (DEV1-M imposé, disque supprimable, zone explicite, clé publique uniquement). Transport des clés vérifié avec de fausses valeurs : longueurs reçues exactes, aucune valeur dans l'environnement Docker du conteneur. Script de secrets de la VM testé sur Ubuntu 24.04 : fichier 600 avec 4 lignes si valide, supprimé si une valeur est invalide ou en trop. Ces contrôles ne prouvent ni les droits du compte, ni la disponibilité de DEV1-M, ni les certificats, ni la vidéo en 4G.

## Diagnostic et clé Riot expirée

```text
sudo systemctl status lol-watch
sudo journalctl -u lol-watch -n 100 --no-pager
```

Pour remplacer la clé Riot : relancer `configure-cloud.ps1` (les quatre valeurs sont réécrites, le service redémarre).
