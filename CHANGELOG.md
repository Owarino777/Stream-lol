# Historique des changements

Historique créé le 6 novembre 2026. La première partie a été reconstituée à partir des 12 commits initiaux du 3 novembre et des essais rapportés pendant le développement. Les entrées datées décrivent les jalons intégrés dans Git ; elles ne constituent pas des versions de produit ni des releases taguées.

## 2026-12-15 — Caméra partagée et postes de diffusion

- Le poste exécute les commandes de [caméra](docs/INSTALLATION-PROF.md#piloter-la-caméra) pour les observations lancées depuis le site ou le lanceur, y compris en mode serveur sans invite. Le clavier du lanceur suit la session du poste et **S** garde la priorité.
- L’administration affiche les [postes connectés](docs/WEB-ET-OBS.md#postes-connectés), leur occupation et l’état de LoL, d’OBS et de la caméra. Un poste choisi garde sa réservation en cas de déconnexion.
- Chaque carte en diffusion, la page du QR et le lecteur mobile ou ordinateur partagent les mêmes commandes. **H** affiche les raccourcis du lecteur. Toute personne disposant du lien peut piloter la caméra.

## 2026-12-15 — Mise à jour pendant une séance Kapsule

- [mettre-a-jour.cmd](docs/DEPLOIEMENT-KUBERNETES.md#mettre-à-jour-pendant-une-séance) publie le site du commit courant en conservant les diffusions, les jetons et le code invité. Le démarrage propose cette commande quand la séance existe déjà.
- Les empreintes par composant limitent les remplacements de pods. L’API attend la disponibilité du nouveau pod. Une modification de MediaMTX qui interromprait des diffusions est bloquée avant publication, sauf accord explicite avec `-AccepterCoupure`.
- Le HPA vidéo reste en place à mode constant. La supervision réutilise les accès existants et met à jour uniquement les valeurs Helm et le tableau de bord modifiés.

## 2026-12-15 — Grafana et Prometheus sur le web

- Le démarrage de séance affiche les [adresses HTTPS de Grafana et Prometheus](docs/DEPLOIEMENT-KUBERNETES.md#supervision-et-débit-des-relais), accessibles aussi sur téléphone. Les tunnels locaux restent disponibles.
- Grafana conserve son formulaire de connexion. Caddy protège l’accès web à Prometheus avec les mêmes identifiants et le limite à la consultation. La désinstallation de la supervision retire le Secret contenant le hachage bcrypt.

## 2026-12-15 — Caméra depuis le téléphone

- Le QR de la diffusion et le lien **Lecteur mobile** donnent accès aux [commandes caméra](docs/INSTALLATION-PROF.md#piloter-la-caméra) quand le jeu les accepte. **Toute personne qui a ce lien peut piloter la caméra.** Les spectateurs partagent le cadrage et le dernier résultat.
- Le lanceur traite les commandes du téléphone et du clavier une par une. **S** garde la priorité. Les [routes caméra](docs/WEB-ET-OBS.md#caméra-partagée) utilisent la session JSON ou PostgreSQL et effacent la file et le résultat à l’arrêt.

## 2026-12-15 — Caméra du spectateur depuis le lanceur

- Pendant la diffusion, les modes `--prof` et `--watch` permettent de suivre un joueur et de régler la caméra, l’affichage et la lecture selon les commandes acceptées par le jeu. **H** affiche [les touches disponibles](docs/INSTALLATION-PROF.md#piloter-la-caméra). **S** reste prioritaire pour arrêter l’observation.
- Le lanceur active automatiquement l’API locale du jeu sur Windows et macOS et sauvegarde chaque fichier avant sa première modification. L’observation continue si les commandes sont indisponibles en direct.

## 2026-12-15 — Domaines Kapsule avec tiret

- Le site et les relais Kapsule utilisent `app-IP.sslip.io` et `video-IP.sslip.io`. Scaleway réattribue souvent la même IP au worker, et Let’s Encrypt délivre au plus 5 certificats par nom et par semaine. Le 15 décembre, `app.IP.sslip.io` avait atteint cette limite (erreur HTTP 429 dans les journaux de Caddy) et le contrôle HTTPS du démarrage échouait. Le code invité et le contrôle du démarrage acceptent la nouvelle forme.

## 2026-12-14 — Panneau d’observation dans le terminal

- En mode `--prof` ou `--watch`, le lanceur affiche le Riot ID, l’état de l’observation et la touche d’arrêt. L’animation accompagne l’attente et le démarrage. Les messages des missions restent lisibles pendant le suivi.
- Dans les terminaux compatibles ANSI, le bandeau et le panneau d’observation gardent un fond sombre. Les couleurs hors cadre restent lisibles sur fond clair et sombre. Le panneau affiche la bordure droite des messages qui tiennent dans le cadre. La recherche de partie et l’adresse du QR s’alignent sur les autres lignes.
- Le menu de l’agent local reprend le bandeau et aligne ses choix. Les [options de dépannage](docs/INSTALLATION-PROF.md#dépannage) permettent de simplifier les cadres avec `LOLWATCH_ASCII=1` et de désactiver couleurs et animation avec `NO_COLOR`. Les journaux conservent le texte brut.
- Les lanceurs Mac, Linux et Windows annoncent la préparation quand une compilation est nécessaire et affichent les erreurs de compilation.

## 2026-12-14 — Refonte visuelle bleu nuit et or

- La connexion, l’administration, la page du QR, le lecteur mobile et la fenêtre de test adoptent le thème bleu nuit et or. Le lecteur met en cache les [polices Cinzel et Inter](THIRD-PARTY-NOTICES.md) et les nouvelles icônes.
- L’administration affiche une jauge de capacité et une carte par observation. Une pastille accompagne le libellé de l’état sur la carte et sur la page du QR. Le QR reste noir sur fond blanc.
- Le lanceur colore les titres, la validité du code, les étapes de diffusion et les erreurs. Les couleurs sont désactivées si la sortie est redirigée ou si la variable `NO_COLOR` existe.

## 2026-12-14 — Plafond du site, code invité et séance Kapsule

- L’administration affiche le nombre d’observations en cours sur le plafond commun aux agents, à l’administration et aux tests. La limite vaut six par défaut et se règle entre 1 et 50. Une demande supplémentaire reçoit HTTP 409. Un rejeu conserve sa session.
- Le code `LOLWATCH2-` utilise une clé invitée renouvelable, distincte de la clé personnelle. Le serveur contrôle les quatre heures de validité et laisse au titulaire 30 minutes pour arrêter sa diffusion. Le lanceur conserve la lecture des codes v1 et redemande le code à l’expiration.
- Sous Windows, [demarrer-seance.cmd et terminer-seance.cmd](docs/DEPLOIEMENT-KUBERNETES.md#séance-en-une-commande) orchestrent les plans avec confirmation, la publication de l’image, les déploiements, la supervision et la suppression. Les deux parcours ont un mode `-Simulation`. La procédure manuelle du cours reste disponible.
- Ajout de scénarios xUnit pour le stockage fichier, PostgreSQL, les routes HTTP et le renouvellement côté agent. La validation du parcours complet sur Kapsule reste à réaliser en séance.

## 2026-12-14 — Observations simultanées sur plusieurs postes

- La limite d’une observation active s’applique désormais à chaque agent. Le lanceur réserve sa propre session. Après un échec, seule une nouvelle observation sur le même agent bloque l’arrêt de l’ancienne.
- L’administration affiche toutes les sessions actives et accepte plusieurs demandes en attente. Les agents libres les prennent de la plus ancienne à la plus récente. Chaque ordre d’arrêt reste réservé à l’agent titulaire.
- Ajout de scénarios de test pour le fichier JSON, PostgreSQL et l’API, ainsi que d’un [essai à deux postes](docs/DEPLOIEMENT-KUBERNETES.md#essai-à-deux-postes) à réaliser en séance.

## 2026-12-14 — Séance Kapsule et agent du poste de TP

### [Séance de 13 h 55 à 15 h 55](docs/DEPLOIEMENT-KUBERNETES.md#séance-du-14-décembre-2026) · Pages 19 à 27

- Scaleway a refusé Kubernetes 1.37.2. Passage à la version 1.37.4. Terraform a créé le réseau privé, le registre et PostgreSQL, puis le cluster, le pool et les règles du pare-feu. Worker DEV1-M `Ready`. Kubeconfig extrait du state local.
- Dans les `initContainers` du relais et de Caddy, kubectl 1.37 tentait de joindre `localhost:8080`. Un kubeconfig explicite, sans secret intégré, utilise le jeton et l'autorité du compte de service. Les pods `api`, `mediamtx` et `caddy` sont passés à l'état `Ready`.
- À la page 24, `/api/public/config` a renvoyé le relais découvert. Certificats `app` et `video` valides. Directive CSP `frame-src` correcte. Trois publications OBS (H264 + Opus) ont atteint MediaMTX via Caddy. **Lecture sur téléphone non validée.** Le lancement du spectateur échoue depuis le [patch 16.24](docs/DEPANNAGE.md). Essai à refaire en séance.
- À la page 26, Metrics Server était présent et `kubectl top` a fonctionné. Premier relevé du HPA `api` à 249 % pour une cible de 60 %. Le démarrage de .NET a suffi pour passer à 5 puis 6 pods avant k6.
- À la page 27, k6 1.4.2 a envoyé 2 883 requêtes à `/api/public/load` sans échec. Médiane de 719 ms et p95 de 2,2 s. CPU de 409 à 443 % sur 6 pods. Les 3 vCPU du worker étaient saturés. [Retour à 1 pod par paliers](docs/DEPLOIEMENT-KUBERNETES.md#relevés-du-hpa-le-14-décembre) environ 13 min après la charge.
- Second plan `No changes`. Le cluster a été détruit juste après, sans désactivation séparée de la route de charge. 6 ressources détruites, `state list` vide. Déconnexion Docker, suppression du kubeconfig, des plans et de la sauvegarde du state. Coût estimé à environ 0,10 €.

### Agent et spectateur

- Le poste du TP utilise la compilation du 14 décembre. Elle inclut l'effacement du jeton OBS après l'arrêt et la recherche de la clé spectateur d'un ami. L'utilisateur a désactivé Smart App Control pour l'exécuter. Il peut le réactiver depuis Sécurité Windows.
- À 16 h 01, hors cloud, la présence du joueur en ARAM (file 450) contenait `lol.spectatorKey` (24 caractères) et `lol.gameId`. Ces champs étaient absents hors partie. L'observation est réservée aux amis. Validé le 14 décembre à 16 h 29 : l'agent a lu la clé dans la présence d'un ami en partie (file 2400), lancé le jeu avec `-SpectatorKey` et `-TargetPuuid`, et la carte s'est affichée 8 s plus tard (« Replay connection ready »).
- À 16 h 42, en local (site et relais dans Docker, téléphone sur le même Wi-Fi), la chaîne complète a fonctionné : session web, agent, observation de l'ami, publication OBS, lecture sur le téléphone. Installeur testé sur ce poste : prérequis, construction, jetons chiffrés, démarrage en diffusion de test et désinstallation complète.

## 2026-12-14 — Opérateur Prometheus et mise à l'échelle vidéo sur Kapsule

Pages 28 à 40 préparées et vérifiées hors ligne, à exécuter sur Kapsule selon le [guide de séance](docs/DEPLOIEMENT-KUBERNETES.md#procédure).

- Les releases `mon` (kube-prometheus-stack 96.2.1) et `adapt` (prometheus-adapter 5.4.4) dans `obs` remplacent les deux charts autonomes. Accès local par redirection, [export Grafana à six panneaux](k8s/monitoring/dashboard-lol-watch.json) et stockage éphémère.
- Le PodMonitor remplace les annotations. La règle `lol_relay_bps` alimente le HPA vidéo de 1 à 3 relais à 4 Mbit/s par pod, sans réduction automatique. Le pool Kapsule peut passer de 1 à 3 workers. Ajout du mode de test OBS et de la relecture des plans avec `show`.
- [Contrôles hors ligne](docs/DEPLOIEMENT-KUBERNETES.md#contrôles-hors-cluster-du-14-décembre) refaits avec Docker. Helm a rendu 46 objets pour `mon` et 11 pour `adapt`, sans PVC. Sur 57 ressources, kubeconform en a validé 56 et ignoré 1 faute de schéma. Aucune invalide. Les 17 ressources de `k8s/*.yaml` sont valides.
- MediaMTX 1.21.3 expose `paths_outbound_bytes` sur `/metrics`. Avec Terraform 1.17.1, `validate` et les 6 tests simulés ont réussi. Le nouveau test du pool échoue sur l'ancien `main.tf`.

## 2026-12-14 — Choix du relais vidéo par l'API sur Kapsule

- Page 24 du support « infra 3 - K8S » implémentée. Publication vérifiée sur un worker. Choix entre plusieurs workers à tester. Les [comptes de service](k8s/rbac.yaml) permettent la lecture des nœuds et la découverte des pods MediaMTX par l'API. Chaque worker configure son relais et son Caddy avec sa propre IPv4 publique.
- Le [nouvel annuaire](src/LoLWatch.Web/Relays/) choisit un relais prêt par charge puis par adresse. La session conserve cette adresse pour OBS, la lecture et le QR. Le lecteur mobile et la CSP acceptent les origines découvertes. La VM et Compose gardent leur relais statique.
- Ajout de [tests sur une API Kubernetes simulée](tests/LoLWatch.Agent.Tests/RelayTests.cs), de [parcours web](tests/LoLWatch.Agent.Tests/WebTests.cs) et d'une [procédure de validation sur téléphone](docs/DEPLOIEMENT-KUBERNETES.md#validation-obs-et-téléphone-page-24).
- Vérifications : 154 tests .NET réussis avec une base PostgreSQL de test (les nouveaux tests échouaient sur le code précédent), formatage vérifié, 14 ressources Kubernetes valides (kubeconform). Caddy joint le relais de son propre worker par le Service `mediamtx` en `internalTrafficPolicy: Local`.

## 2026-12-14 — Première préparation de la supervision sur Kapsule (remplacée)

### Prometheus et Grafana

- [Installation et désinstallation](scripts/install-monitoring.ps1) avec [Helm 3.22.2 dans Docker](scripts/helm.ps1). Les [valeurs des charts](k8s/monitoring/) limitent les ressources sur le worker unique, sans volume persistant. Prometheus conserve les mesures pendant 6 h.
- Le mot de passe Grafana est saisi masqué et transmis à kubectl sur son entrée standard. La [redirection locale](scripts/grafana.ps1) donne accès au tableau de bord « LoL Watch — API et relais » pour suivre les réplicas, le CPU par pod et l'état de collecte pendant k6.
- Ajout initial des annotations de collecte sur le port 9998 du [relais](k8s/mediamtx.yaml). L'action `metrics` de MediaMTX est exclue de l'authentification. Le port reste interne au cluster. La [procédure actuelle](docs/DEPLOIEMENT-KUBERNETES.md#supervision-et-débit-des-relais) utilise un PodMonitor.

### Vérifications hors cluster

- Les trois nouveaux scripts ont passé le parseur PowerShell. Le rendu Helm des deux charts épinglés avec leurs valeurs comptait 19 ressources valides pour kubeconform et aucun PVC.

### En séance le 14 décembre

- L'ancienne installation `prometheus` et `grafana` dans `monitoring` comptait 4 pods `Running` et 0 PVC. Grafana était accessible en local et le tableau de bord s'est affiché. Cette installation a été retirée en fin de séance.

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
