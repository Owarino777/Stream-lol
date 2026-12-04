# Déploiement Scaleway Serverless — variante secondaire

> **Chemin principal : la [VM DEV1-M](DEPLOIEMENT-SCALEWAY.md) du PDF.** Serverless Containers n'expose pas le port média 8189 : la lecture vidéo sur téléphone, exigée page 11, n'y est pas possible sans relais supplémentaire. Ce module reste disponible si l'enseignant demande explicitement cette variante.

État au 4 décembre 2026. Voir [l'avancement](AVANCEMENT.md) pour le bilan et [le guide VM](DEPLOIEMENT-SCALEWAY.md) pour la variante initiale du PDF.

## Décision du 1er décembre 2026

Le PDF décrit une VM DEV1-M créée par Terraform. Après échange avec l'enseignant, l'équipe utilise **Container Registry + Serverless Containers** pour le web. L'enseignant a confirmé :

- un **plan Terraform** est exigé pour cette variante ;
- les ressources doivent être **détruites en fin de séance** (`terraform destroy` avant 17 h) ;
- l'équipe reprend plus tard, sur son initiative.

**Question encore ouverte** : où héberger **MediaMTX** pour la lecture sur téléphone en 4G/5G ? Serverless Containers n'expose qu'un port HTTP(S) ; le relais a besoin du port média 8189 (UDP/TCP) et appelle aujourd'hui `http://web:8080/api/media/auth`, adresse interne à Compose ([mediamtx.yml](../deploy/mediamtx.yml)). Un relais hébergé ailleurs devra connaître l'URL HTTPS publique du web pour son authentification. Un serveur TURN peut aider au transport WebRTC, mais ne remplace pas MediaMTX.

## Séance du 1er décembre — ce qui a réellement été fait

| Étape | Résultat |
| --- | --- |
| Namespace Serverless et registre `lol-watch-roman-malik` (fr-par) | Créés dans la console. |
| Image web | Poussée : `lol-watch-web:tp-serverless`, digest `sha256:936e6f37cc0b…30dad5`. |
| Plan Terraform réel du conteneur | `Plan: 1 to add, 0 to change, 0 to destroy.` — **non appliqué**. |
| Conteneur web | **Jamais déployé** (formulaire laissé sans Deploy). |
| Nettoyage | Import des 2 namespaces dans un state dédié, `Plan: 0 to add, 0 to change, 2 to destroy.`, puis `Destroy complete! Resources: 2 destroyed.` à 16 h 36. State vide ; l'image distante a disparu avec le registre. |

Le journal complet est conservé hors dépôt. Les scripts de cette séance (`.tools/scaleway-serverless-plan`) sont remplacés par le module versionné ci-dessous.

## Séance du 4 décembre — déploiement réel par Terraform

La VM DEV1-M a d'abord été tentée : `apply` refusé (`insufficient permissions: create ssh_key`, puis `write volume` sur le disque SBS). Les droits du compte ne couvrent ni IAM ni Block Storage ; IP et groupe de sécurité créés puis supprimés (`2 destroyed`). La clé SSH passe désormais par cloud-init (plus de `scaleway_iam_ssh_key`).

| Étape | Résultat |
| --- | --- |
| Phase 1 (registre + namespace) | `2 to add` relu, `2 added`. |
| Image | Poussée, digest `sha256:936e6f37…30dad5`. |
| Phase 2 (conteneur web) | `1 to add` relu, `1 added` ; `/health` = 200. |
| Tests | Connexion admin, recherche Riot et création de session ; agent connecté, spectateur LoL lancé, OBS configuré, arrêt reçu. Vidéo impossible : pas de MediaMTX dans le cloud (QR vers `127.0.0.1:8889`). |
| Second plan | `memory_limit_bytes` arrondi par l'API (corrigé), puis **No changes**. |
| Suppression | `3 to destroy` relu, `3 destroyed`, `state list` vide. Plans et sauvegarde du state (secrets) effacés, `docker logout`. |

Pour la vidéo et la suite (Kubernetes, PDF « infra 3 »), demander les droits Block Storage, Kubernetes, VPC et Relational Database.

## Module `infra/scaleway-serverless`

Un seul state couvre tout le périmètre de l'équipe, en deux phases relues chacune par un plan complet (sans `-target`) :

| Phase | `deploy_web` | Ressources |
| --- | --- | --- |
| 1 | `false` | Registre privé + namespace Serverless `lol-watch-EQUIPE` |
| 2 | `true` | + conteneur `lol-watch-web` (port 8080, HTTPS uniquement, 1 instance) |

Choix et limites :

- **`max_scale = 1` imposé** : sessions en mémoire et dans un fichier sur disque éphémère. Un redémarrage marque les sessions actives en échec ([SessionStore.cs](../src/LoLWatch.Web/Sessions/SessionStore.cs)).
- **`min_scale = 1` par défaut** pour la démo (pas de démarrage à froid). `0` est accepté mais fait perdre les sessions à la mise en veille.
- **`container_privacy = "public"` par défaut** : l'endpoint est protégé par les jetons de l'application (`ADMIN_TOKEN`, `AGENT_TOKEN`). En `private`, Scaleway exige un `X-Auth-Token` IAM que l'agent et le navigateur n'envoient pas : **à valider avec l'enseignant**.
- **Secrets** : passés par `TF_VAR_app_secrets` (saisie masquée), marqués `sensitive`, mais **stockés en clair dans le state** et dans tout plan binaire enregistré. State, sauvegardes et `*.tfplan` sont exclus de Git ; pour le rendu, conserver une sortie texte du plan, pas le fichier binaire.
- **Clé Riot** : une clé de développement expire après 24 h ; en générer une le jour du test.
- `media_url` (origine HTTPS du relais) reste vide tant que l'hébergement de MediaMTX n'est pas décidé.

Vérifié le 4 décembre 2026 sans ressource réelle : `fmt`, `validate` avec le schéma du provider 2.89.0 et **8 tests** à provider simulé (phases 1 et 2, refus de secrets absents ou faibles, URL média HTTP, projet fictif, région invalide, tag `latest`).

## Procédure de reprise

Smart App Control bloque le provider Terraform sous Windows : [scripts/terraform-scaleway.ps1](../scripts/terraform-scaleway.ps1) (option `-Module serverless`) exécute Terraform dans Docker et demande les clés en saisie masquée.

### 0. Prérequis

- Docker Desktop démarré ; clé API Scaleway valide sur le projet de l'école ; Project ID confirmé.
- Réponse de l'enseignant sur MediaMTX et sur `public`/`private`.
- `infra/scaleway-serverless/terraform.tfvars` créé à partir de l'exemple (`project_id`, `team_id = "roman-malik"`, `region = "fr-par"`, `deploy_web = false`).

### 1. Phase 1 — registre et namespace

```powershell
.\scripts\terraform-scaleway.ps1 -Module serverless init
.\scripts\terraform-scaleway.ps1 -Module serverless plan -out=phase1.tfplan
```

Relire : `2 to add, 0 to change, 0 to destroy`, noms `lol-watch-roman-malik`. Capture, puis :

```powershell
.\scripts\terraform-scaleway.ps1 -Module serverless apply phase1.tfplan
.\scripts\terraform-scaleway.ps1 -Module serverless output
```

### 2. Pousser l'image

L'image locale `lol-watch-web:tp-serverless` existe toujours ; la reconstruire si le code a changé (`docker build -t lol-watch-web:tp-serverless .`).

```powershell
docker login rg.fr-par.scw.cloud/lol-watch-roman-malik -u nologin   # mot de passe : Secret key, saisie masquée
docker tag lol-watch-web:tp-serverless rg.fr-par.scw.cloud/lol-watch-roman-malik/lol-watch-web:tp-serverless
docker push rg.fr-par.scw.cloud/lol-watch-roman-malik/lol-watch-web:tp-serverless
```

Noter le digest affiché.

### 3. Phase 2 — conteneur web

Passer `deploy_web = true` (et `media_url` si décidé) dans `terraform.tfvars`, puis :

```powershell
.\scripts\terraform-scaleway.ps1 -Module serverless -WithAppSecrets plan -out=phase2.tfplan
```

Relire : `1 to add, 0 to change, 0 to destroy`. Capture, puis `apply phase2.tfplan` et `output` pour `web_url`.

### 4. Tests

1. Ouvrir `web_url` (certificat HTTPS), `/health` doit répondre.
2. `agent.cmd --server WEB_URL` avec LoL et OBS ouverts.
3. Créer une session ; si le relais est en place, scanner le QR en 4G/5G, vérifier image et son, tester Arrêter.
4. `.\scripts\terraform-scaleway.ps1 -Module serverless -WithAppSecrets plan` → **No changes** (capture).

### 5. Suppression avant la fin de séance

```powershell
.\scripts\terraform-scaleway.ps1 -Module serverless -WithAppSecrets plan -destroy -out=destroy.tfplan
.\scripts\terraform-scaleway.ps1 -Module serverless apply destroy.tfplan
.\scripts\terraform-scaleway.ps1 -Module serverless state list   # doit être vide
```

Relire `0 to add, 0 to change, 3 to destroy` (2 en phase 1). Vérifier ensuite dans la console que le conteneur, le namespace, le registre et ses images ont disparu, sans toucher aux ressources des autres équipes.
