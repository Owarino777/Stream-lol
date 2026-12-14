# Historique des changements

Historique créé le 6 novembre 2026. La première partie a été reconstituée à partir des 12 commits initiaux du 3 novembre et des essais rapportés pendant le développement. Les entrées datées décrivent les jalons intégrés dans Git ; elles ne constituent pas des versions de produit ni des releases taguées.

## 2026-12-14 — Choix du relais vidéo par l'API sur Kapsule

- Page 24 du support « infra 3 - K8S » implémentée, à valider en séance. Les [comptes de service](k8s/rbac.yaml) permettent la lecture des nœuds et la découverte des pods MediaMTX par l'API. Chaque worker configure son relais et son Caddy avec sa propre IPv4 publique.
- Le [nouvel annuaire](src/LoLWatch.Web/Relays/) choisit un relais prêt par charge puis par adresse. La session conserve cette adresse pour OBS, la lecture et le QR. Le lecteur mobile et la CSP acceptent les origines découvertes. La VM et Compose gardent leur relais statique.
- Ajout de [tests sur une API Kubernetes simulée](tests/LoLWatch.Agent.Tests/RelayTests.cs), de [parcours web](tests/LoLWatch.Agent.Tests/WebTests.cs) et d'une [procédure de validation sur téléphone](docs/DEPLOIEMENT-KUBERNETES.md#validation-obs-et-téléphone-page-24).
- Vérifications : 154 tests .NET réussis avec une base PostgreSQL de test (les nouveaux tests échouaient sur le code précédent), formatage vérifié, 14 ressources Kubernetes valides (kubeconform). Caddy joint le relais de son propre worker par le Service `mediamtx` en `internalTrafficPolicy: Local`.

## 2026-12-14 — Préparation de la supervision sur Kapsule

### Prometheus et Grafana

- [Installation et désinstallation](scripts/install-monitoring.ps1) avec [Helm 3.22.2 dans Docker](scripts/helm.ps1). Les [valeurs des charts](k8s/monitoring/) limitent les ressources sur le worker unique, sans volume persistant. Prometheus conserve les mesures pendant 6 h.
- Le mot de passe Grafana est saisi masqué et transmis à kubectl sur son entrée standard. La [redirection locale](scripts/grafana.ps1) donne accès au tableau de bord « LoL Watch — API et relais » pour suivre les réplicas, le CPU par pod et l'état de collecte pendant k6.
- Ajout des annotations de collecte sur le port 9998 du [relais](k8s/mediamtx.yaml). L'action `metrics` de MediaMTX est exclue de l'authentification (le port n'est joignable que dans le cluster). La [procédure Kubernetes](docs/DEPLOIEMENT-KUBERNETES.md#supervision--prometheus-et-grafana) précise l'ordre de la séance.

### Vérifications hors cluster

- Les trois nouveaux scripts ont passé le parseur PowerShell. `helm template` des deux charts épinglés avec leurs valeurs : 19 ressources valides pour kubeconform, aucun PVC. L'installation et la collecte sur Kapsule restent à vérifier.

## 2026-12-04 — TP Kubernetes sur Kapsule et préparation du test de charge

### Déploiement

- Pages 19 à 23 du support « infra 3 - K8S » réalisées. Le module [infra-kapsule](infra-kapsule/main.tf) crée le réseau privé, le cluster Kapsule 1.37.2, le pool d'un seul worker DEV1-M, PostgreSQL 16 managé sur le réseau privé et le registre privé. L'image publiée porte le tag `tp1`.
- [kubectl.ps1](scripts/kubectl.ps1) lance kubectl dans Docker. [configure-k8s.ps1](scripts/configure-k8s.ps1) relève l'IP publique du worker, crée la configuration et les secrets, puis applique les manifestes de l'API, de MediaMTX et de Caddy.
- Terraform ouvre le pare-feu du worker sur les ports TCP 80, 443, 8189 et 30080, ainsi que sur le port UDP 8189. Caddy assure le HTTPS pour le web et la signalisation vidéo.
- Un seul relais MediaMTX a servi la vidéo. La sélection par l'API d'un relais parmi plusieurs workers (page 24) reste à implémenter si l'enseignant la demande.

### Sessions

- Avec `DATABASE_URL`, les pods de l'API partagent les sessions dans PostgreSQL. Une transaction avec verrou consultatif assure la remise unique de chaque mission à l'agent. Le serveur efface la clé spectateur dès cette remise. La VM conserve le stockage JSON à une seule instance.

### Vérifications en séance

- L'enseignant a validé la lecture vidéo sur téléphone par QR code. Pendant la diffusion, le pod de l'API a été supprimé. Après son remplacement, l'agent a accepté l'ordre d'arrêt pour la même session, retrouvée dans PostgreSQL (page 22).
- Les 6 ressources Terraform ont été détruites et `state list` était vide. Le second plan de contrôle `No changes` du cluster n'a pas été effectué. Voir le [compte rendu Kubernetes](docs/DEPLOIEMENT-KUBERNETES.md#séance-du-4-décembre-2026).

### Préparation des pages 26 et 27

- [HPA de l'API](k8s/hpa-api.yaml) prévu pour 1 à 6 pods avec une cible de 60 % de la demande CPU. La route `/api/public/load` effectue un calcul borné sans appel à Riot et n'existe qu'avec `LOAD_TEST_ROUTE=true`.
- Ajout du [scénario k6](k6/charge.js), de [son lanceur](scripts/k6.ps1) et du [suivi horodaté du HPA](scripts/watch-hpa.ps1). Un essai k6 de 10 secondes a eu lieu en local. Le HPA et le scénario de charge n'ont jamais été exécutés sur Kapsule.

### Vérifications hors cluster

- Les 6 tests PostgreSQL et le test de la route de charge portent la suite à 130 tests .NET. Les 130 ont réussi avec `LOLWATCH_TEST_POSTGRES`. Sans cette variable, 124 réussissent et les 6 tests PostgreSQL sont ignorés.
- Le module Kapsule compte 6 tests Terraform simulés, dont un sur les ports du worker. kubeconform a validé les 8 ressources des manifestes Kubernetes.

## 2026-12-04 — TP VM réalisé et protection des clés

### Déploiement

- TP « Infra 2 - Scaleway » réalisé (pages 11 à 18). L'enseignant a relu et validé le plan de 3 ressources (IP publique, groupe de sécurité, VM DEV1-M). Après `apply` et la fin de cloud-init, `configure-cloud.ps1` a transmis les secrets par SSH.
- Deux adaptations liées aux droits du compte ont permis le déploiement. Faute de droit Block Storage, un disque local `l_ssd` de 40 Go remplace le SBS de 20 Go (validé par l'enseignant). Faute de droit IAM, cloud-init installe la clé SSH publique à la place de `scaleway_iam_ssh_key`.
- `scripts/terraform-scaleway.ps1` (modules `vm` et `serverless`) : Terraform dans Docker ; clés Scaleway saisies masquées et transmises sur l'entrée standard du conteneur (absentes des arguments, de `docker inspect`, des fichiers et de l'historique) ; seules les commandes du cours sont acceptées et `apply` exige un plan relu.
- `scripts/configure-cloud.ps1` corrigé : le script distant (here-string avec guillemets doubles et fins de ligne CRLF) aurait été altéré par Windows PowerShell 5.1. Script d'une ligne sans guillemet double, `ssh` sans question possible pendant l'envoi des secrets, fichier distant supprimé s'il ne contient pas exactement les quatre valeurs attendues.

### Agent

- Le [correctif de l'agent](src/LoLWatch.Agent/Infrastructure/ObsController.cs) efface le jeton de publication MediaMTX du profil OBS « LoL Watch » après l'arrêt du flux. Smart App Control bloque les nouvelles compilations sur le poste du TP. Avec celle du 1er décembre, il faut encore effacer ce jeton manuellement.

### Vérifications

- Certificat HTTPS valide, lecture vidéo par QR code sur téléphone en réseau mobile validée par l'enseignant et bouton **Arrêter** confirmé. Second plan `No changes`, puis 3 ressources détruites et `state list` vide. Voir le [compte rendu VM](docs/DEPLOIEMENT-SCALEWAY.md#séance-du-4-décembre-2026--tp-réalisé).
- À ce stade, la suite comptait 123 tests .NET. Le nouveau script a permis de lancer 6 tests Terraform VM et 8 Serverless. Le transport des clés a été vérifié avec de fausses valeurs et le script distant testé sur Ubuntu 24.04 (cas valide, valeur invalide, ligne en trop).

## 2026-12-04 — variante Serverless et contournement de Smart App Control

### Déploiement

- Module `infra/scaleway-serverless` : registre privé, namespace Serverless et conteneur web dans un même state, en deux phases (`deploy_web`). Une seule instance, HTTPS uniquement, secrets en variables secrètes, 8 tests à provider simulé.
- Lanceur Terraform dans Docker, remplacé le même jour par `scripts/terraform-scaleway.ps1` (voir ci-dessus).
- Le 1er décembre, l'image a été poussée et le plan du conteneur établi sans `apply`. Les deux namespaces créés dans la console ont été détruits.
- Le 4 décembre, le [déploiement Serverless](docs/DEPLOIEMENT-SERVERLESS.md) a permis de tester le site et l'agent, sans vidéo faute de port 8189. Après correction de l'arrondi de la mémoire, le second plan a donné `No changes`. Les 3 ressources ont été détruites et l'état Terraform était vide. Cette variante reste secondaire.

### Poste Windows

- `agent.cmd` et `scripts/start-web.ps1` lancent .NET avec `UseAppHost=false`, Smart App Control bloquant l'exécutable hôte généré.

### Vérifications

- 118 tests .NET et formatage réussis dans Docker ; 6 tests Terraform du module VM après correction du formatage de leur fichier.

## 2026-11-06 — arrêt spectateur, préparation du TP et documentation

### Corrections de l'agent

- Arrêt du mode Watch lancé par cet agent, distinct du mode spectateur natif. Le mode natif conserve sa commande LCU ; Watch utilise une fermeture ciblée du processus possédé.
- Vérification du chemin du jeu, de son parent LCU, de sa date de création et des arguments spectateur attendus avant toute fermeture. Refus en cas de redémarrage du client, de processus ambigu ou de changement vers une autre activité.
- Lecture du chemin Windows avec les droits minimaux lorsque CIM masque certaines métadonnées. Si la ligne de commande est absente, recoupement avec un unique en-tête de journal de lancement récent de la même installation.
- Demande de fermeture de fenêtre, puis terminaison de ce seul processus si nécessaire après nouvelle vérification. Confirmation de la sortie et du retour LCU avant d'annoncer le succès.
- Protection des arguments sensibles dans les erreurs et conservation de l'appartenance à la session après un échec d'arrêt afin de permettre une nouvelle demande explicite.

### Vérifications

- 118 tests .NET réussis en configuration Debug le 6 novembre 2026 ; contrôle du formatage et de l'absence d'erreurs d'espacement Git.
- Fermeture réelle d'une observation vérifiée sur Windows : jeu spectateur fermé, client LoL conservé et état Watch revenu à None.
- L'utilisateur a ensuite confirmé le lancement d'une nouvelle observation et sa fermeture avec l'option 3 dans la même instance de l'agent.
- Le cycle complet du bouton web Arrêter avec cette version reste à rejouer. L'arrêt distant du mode de test sans Riot avait déjà été validé.

### Documentation

- Cas de téléchargement spectateur intermittent : première tentative en échec, seconde réussie pour la même partie avec la même clé et le même serveur. L'hypothèse de disponibilité différée des données est séparée du constat ; aucun retry automatique du lancement n'est ajouté.
- Mise à jour des procédures d'arrêt, du bilan des deux supports de cours et des résultats de test sur téléphone.
- Écarts entre le Terraform préparé et le nouveau TP Scaleway explicités avant tout déploiement.

### Préparation Scaleway sur le compte partagé

- Type de VM fixé par défaut à DEV1-M et validation refusant toute autre valeur, conformément au message de l'enseignant.
- Disque racine SBS explicite : 20 Go, 5 000 IOPS et suppression avec la VM.
- Organisation et équipe obligatoires, portée de projet explicite et ressources marquées par l'équipe pour éviter des noms génériques sur le compte partagé.
- 4 tests Terraform avec provider simulé réussis, configuration et formatage validés. Aucun plan authentifié, apply ou destroy réel exécuté ; le projet attribué et la zone restent à confirmer.
- Audit détaillé des diapositives : composants du MVP séparés de l'architecture cible non implémentée (Kubernetes, autoscaling, PostgreSQL, supervision, favoris, commandes caméra et gestion de plusieurs postes/relais).
- Archive de déploiement renforcée : exclusion des données de sessions et des fichiers .env locaux, même présents sous les dossiers source.
- Alignement technique complémentaire : clé SSH IAM dédiée au projet, zone obligatoire et explicite sur les ressources, chemin de clé publique .pub validé et provider séparé dans providers.tf.
- Fichier cloud-init.yaml séparé ; rendu YAML vérifié avec valeurs factices et sans secrets applicatifs.
- Outputs web_url et mediamtx_base_url ajoutés ; application_url et media_url conservés pour les procédures existantes.
- Total porté à 6 tests Terraform simulés réussis. Aucun plan authentifié ni création réelle ; noms de projet, équipe, zone et permissions toujours à confirmer.

### Pour utiliser le correctif

Fermer l'ancienne instance de l'agent, puis relancer `agent.cmd` ou `agent.cmd --server URL`. Une observation Watch doit être lancée et arrêtée par la même instance ; une observation héritée d'un ancien agent nécessite une sortie manuelle. Aucun secret n'est à remettre dans Git et aucune migration de données n'est nécessaire.

### Versionnement

Modifications regroupées en trois commits : correctif de l'agent et tests, protections de la préparation cloud et archive, puis documentation et audit. Chaque groupe contient au maximum 10 fichiers. Le code Terraform commité ne crée pas de ressources par lui-même ; aucun workflow GitHub de déploiement automatique n'est ajouté.

La préparation technique complémentaire du TP et sa documentation sont sauvegardées dans deux groupes supplémentaires, respectivement neuf et quatre fichiers. Les contrôles utilisent un provider simulé, sans opération sur le compte de l'enseignant.

## 2026-11-03 — première base versionnée

Ces éléments correspondent au snapshot initial poussé dans le dépôt privé Stream-lol, en 12 commits cohérents de 4 à 10 fichiers chacun.

### Ajouts

- Solution C#/.NET 10 avec domaine partagé, agent Windows et serveur ASP.NET Core ; versions SDK et dépendances figées.
- Recherche Riot ID → PUUID → partie active EUW, contrôle des données reçues et masquage des secrets.
- Menu local de l'agent, découverte des accès LCU par lockfile et lancement de l'observation selon les arguments du cours.
- Client WebSocket OBS authentifié, vérification du profil et de la scène, configuration WHIP en 1280 × 720, 30 images/s et 4000 kbit/s.
- Missions authentifiées du serveur vers l'agent, sessions uniques, création idempotente, stockage JSON et arrêt d'une session possédée.
- Commande web, QR code local, lecteur WebRTC et fichiers de PWA. Pas de cache de secrets, d'API ou de vidéo.
- Mode de test sans Riot, fenêtre de test animée et tonalité optionnelle.
- Dockerfile, Compose pour le web et MediaMTX, configuration HTTPS Caddy et préparation Terraform/cloud-init Scaleway.
- Tests du domaine, des clients, des missions, des sessions et des permissions ; guides de lancement, de test et de déploiement.

### Comportements et protections déjà présents dans ce snapshot

- Reconnaissance de WatchInProgress même lorsque le gameflow principal reste à l'accueil.
- Attente de la confirmation OBS lors de l'arrêt du flux.
- Validation immédiate des clés saisies dans le script web ; erreur de configuration concise et sans secret.
- Diagnostic explicite du mot de passe WebSocket OBS refusé.
- Lecteur sans sélection implicite de `/test`, avec refus des sessions terminées ou en échec.
- Exclusion Git des secrets, états et plans Terraform, données locales, outils téléchargés et fichiers de compilation.

### Vérifications et limites à cette date

- 86 tests réussis sur une archive du contenu commité dans un conteneur .NET.
- Mode de test validé sur téléphone : QR code, vidéo, son et arrêt. Une vraie partie LoL a ensuite été lue sur téléphone par QR code.
- L'arrêt Watch par la LCU était refusé ; cette limite est traitée dans les travaux du 6 novembre ci-dessus.
- Infrastructure seulement préparée et contrôlée sans création cloud réelle. Installation HTTPS de la PWA non validée sur téléphone.

## Références de suivi

- [État du projet et critères restant à vérifier](docs/AVANCEMENT.md).
- [Incidents connus et diagnostic](docs/DEPANNAGE.md).
- [Historique Git du dépôt](https://github.com/Owarino777/Stream-lol/commits/main/).
