# État du projet et critères de validation

Dernière mise à jour : 14 décembre 2026. Ce suivi ne constitue pas une déclaration de conformité RGAA ou Opquast.

## Résultat actuel

Le 4 décembre, l'enseignant a validé la lecture vidéo sur téléphone après scan du QR code lors des deux TP, d'abord sur la **VM Scaleway** puis sur **Kubernetes Kapsule**. Le bouton **Arrêter** a été confirmé sur la VM. Sur Kapsule, la session a été retrouvée après le remplacement du pod de l'API en pleine diffusion.

Le [14 décembre sur Kapsule](DEPLOIEMENT-KUBERNETES.md#séance-du-14-décembre-2026), trois publications OBS ont atteint le relais du worker. **Lecture sur téléphone non validée ce jour-là.** Le lancement du spectateur LoL échoue depuis le patch 16.24. Le choix du relais entre plusieurs workers reste à tester.

Le HPA de l'API a atteint 6 pods avant k6. Il est revenu à 1 pod environ 13 min après la charge. Le second plan a donné `No changes` sur Kapsule comme sur la VM et la variante Serverless. Les ressources des trois déploiements ont été supprimées et les états Terraform étaient vides.

## Premier support — infra.pdf

| Pages | Exigence | État | Preuve ou limite |
| --- | --- | --- | --- |
| 4 | OBS → conteneur MediaMTX, WHIP et lecteur WebRTC sur mobile | Validé en local | L'utilisateur a confirmé vidéo et son sur son téléphone. |
| 5–6 | Recherche Riot ID → PUUID → partie active EUW | Validé | Recherche réelle puis ouverture de la partie. Les clés restent masquées. |
| 6 | Lancer l'observation depuis l'agent | **Validé de nouveau le 14 décembre (patch 16.24)** | [L'observation est désormais réservée aux amis](DEPANNAGE.md). Validé le 14 décembre à 16 h 29 : l'agent a lu la clé dans la présence d'un ami en partie (file 2400), lancé le jeu avec `-SpectatorKey` et `-TargetPuuid`, et la carte s'est affichée 8 s plus tard (« Replay connection ready »). |
| 6 | Quitter l'observation sur demande | Validé depuis le menu local | Option 3 confirmée le 6 novembre. Le spectateur se ferme et le client LoL reste ouvert. |
| 7 | Recherche déportée au web et missions transmises à l'agent | Validé | Session réelle lancée depuis le web, état Watch reconnu et flux lu. |
| 7 | Capture du jeu, résolution, fréquence et débit fixes | Validé sur le poste testé | Capture du jeu et du son avec OBS en 1280 × 720, à 30 images/s et 4 000 kbit/s. |
| 8 | Identifiant unique, relais conservé, liens dynamiques et QR | Validé en local et dans le cloud | Lecture sur téléphone via le QR de la session. |
| 7–8 | Arrêt web de bout en bout | Validé dans le cloud | Le 4 décembre sur la VM, l'agent a confirmé la commande du bouton **Arrêter** (`stop acceptée`). |
| 9–10 | Présentation Terraform et exemple Nginx | Explication consultée | L'exécution de l'exemple Nginx n'est pas documentée. |
| 11 | VM cloud, réseau, démarrage Compose et vidéo sur téléphone | Réalisé le 4 décembre | Lecture en réseau mobile validée par l'enseignant. Le tableau suivant détaille le TP. |

## Deuxième support — Infra 2 - Scaleway.pdf

Les pages 1 à 10 reprennent le parcours précédent. Le [compte rendu du TP VM du 4 décembre 2026](DEPLOIEMENT-SCALEWAY.md#séance-du-4-décembre-2026--tp-réalisé) consigne les résultats des pages 11 à 18. Les numéros suivent les pages physiques du PDF.

| Pages | Travail demandé | Résultat du 4 décembre |
| --- | --- | --- |
| 11 | Démonstration du site et de la vidéo | Site HTTPS accessible et vidéo lue sur téléphone en réseau mobile. |
| 12 | Accès au projet de l'équipe, zone et SSH | Accès API et SSH utilisés pour le déploiement. L'enseignant a validé le disque local ; la clé SSH installée par cloud-init figurait dans le plan qu'il a validé. |
| 13 | VM DEV1-M, IP publique et groupe de sécurité | Le [module VM](../infra/scaleway/main.tf) définit ces trois ressources. Faute de droit Block Storage, le disque local `l_ssd` de 40 Go remplace le SBS de 20 Go. |
| 13 | Clé SSH et démarrage | Faute de droit IAM, [cloud-init](../infra/scaleway/cloud-init.yaml) installe la clé publique à la place de `scaleway_iam_ssh_key`. Il installe aussi Docker et Compose v2. |
| 14 | Plan, application et sorties Terraform | L'enseignant a relu et validé le plan (`3 to add`). Terraform a créé les 3 ressources lors de l'exécution de `apply`. Les [sorties](../infra/scaleway/outputs.tf) comprennent `public_ip`, `web_url` et `mediamtx_base_url`. |
| 15–16 | Démarrage du web et de MediaMTX, connexion de l'agent | cloud-init terminé (`status: done`), secrets transmis par SSH avec [configure-cloud.ps1](../scripts/configure-cloud.ps1), certificat HTTPS valide et réponse HTTP 200 sur `/health`. |
| 17 | Lecture mobile, arrêt et second plan | QR lu sur téléphone en réseau mobile et vidéo validée par l'enseignant. Bouton **Arrêter** confirmé. Second plan Terraform `No changes`. |
| 18 | Suppression | Plan de suppression relu, 3 ressources détruites et `state list` vide. |

Sur la VM, les sources sont déployées dans `/opt/lol-watch`. L'agent refuse d'envoyer le flux et sa clé vers une adresse publique en HTTP. Caddy sert donc le web et la signalisation vidéo en HTTPS. Le média WebRTC passe directement par le port 8189 en UDP ou TCP.

### Variante Serverless (secondaire)

| Séance | Déploiement et essais | Suppression |
| --- | --- | --- |
| 1er décembre 2026 | Registre et namespace créés dans la console, image poussée. Le plan du conteneur web (`1 to add`) n'a pas été appliqué ce jour-là. | Deux namespaces importés puis détruits, état Terraform vide. |
| 4 décembre 2026 | Déploiement en deux phases. Site et agent testés jusqu'au lancement du spectateur et à la réception de l'arrêt. Aucune vidéo, car Serverless Containers n'expose pas le port média 8189. | Second plan `No changes` après correction de l'arrondi de la mémoire, 3 ressources détruites et état Terraform vide. |

Le [guide Serverless](DEPLOIEMENT-SERVERLESS.md) détaille les deux séances. La VM reste la procédure principale pour le TP « Infra 2 - Scaleway ».

## Troisième support — infra 3 - K8S (pages 18 à 40)

Les pages 19 à 23 ont été réalisées le [4 décembre 2026](DEPLOIEMENT-KUBERNETES.md#séance-du-4-décembre-2026). La [séance du 14 décembre](DEPLOIEMENT-KUBERNETES.md#séance-du-14-décembre-2026) a couvert les pages 19 à 27. Les comptes rendus ne détaillent pas d'étape distincte pour les pages 18 et 25.

| Page | Travail demandé | État et preuve |
| --- | --- | --- |
| 19 | Réseau privé, cluster et pool de workers | Le 4 décembre, le cluster utilisait Kubernetes 1.37.2. Le 14 décembre, Scaleway a refusé cette version. [Kubernetes 1.37.4](../infra-kapsule/main.tf) a été déployé avec un worker DEV1-M `Ready`. |
| 20 | Accès au cluster et registre privé | Accès par [kubectl.ps1](../scripts/kubectl.ps1) et image `lol-watch-web:tp1` poussée dans le registre privé. |
| 21 | Déploiement de l'API | Le [pod de l'API](../k8s/api.yaml) a démarré avec les paramètres et secrets fournis par [configure-k8s.ps1](../scripts/configure-k8s.ps1). |
| 22 | NodePort et persistance des sessions | Réponse HTTP 200 sur le port 30080. Après suppression du pod de l'API pendant la diffusion, l'agent a signalé « Serveur indisponible », puis `stop acceptée` pour **la même session**, retrouvée dans PostgreSQL 16 managé sur le réseau privé. |
| 23 | Premier relais vidéo | [MediaMTX](../k8s/mediamtx.yaml) et [Caddy](../k8s/caddy.yaml) déployés. HTTPS pour le web et la signalisation. Le 4 décembre, l'enseignant a validé la lecture sur téléphone par QR code. |
| 24 | Un relais par worker, choisi par l'API | Le 14 décembre, `/api/public/config` a renvoyé le [relais découvert](DEPLOIEMENT-KUBERNETES.md#un-relais-par-worker-page-24). Trois publications OBS (H264 + Opus) ont atteint MediaMTX via Caddy. **Lecture sur téléphone à refaire.** Vérifier aussi le choix entre deux workers. |
| 26 | Mise à l'échelle de l'API selon le CPU | Metrics Server présent, `kubectl top` fonctionnel. Premier relevé du [HPA](../k8s/hpa-api.yaml) à 249 % pour une cible de 60 %. Le pic CPU au démarrage de .NET a porté l'API à 5 puis 6 pods **avant k6**. |
| 27 | [Charge k6](../k6/charge.js) et [suivi du HPA](../scripts/watch-hpa.ps1) | 2 883 requêtes, 0 échec. Médiane de 719 ms, p95 de 2,2 s. CPU de 409 à 443 % sur 6 pods, worker de 3 vCPU saturé. [Retour par paliers](DEPLOIEMENT-KUBERNETES.md#relevés-du-hpa-le-14-décembre) à 3, 2 puis 1 pod `Ready` environ 13 min après k6. |

Le 4 décembre, l'enseignant a validé le plan initial de 5 ressources. Terraform a ensuite ajouté les règles du pare-feu du worker (TCP 80, 443, 8189 et 30080, UDP 8189). Le second plan n'a pas été effectué ce jour-là. Le plan de suppression a été relu, les 6 ressources ont été détruites et `state list` était vide.

Le 14 décembre, Terraform a créé 3 ressources puis 3 après correction de la version. L'ancienne supervision (`prometheus` et `grafana` dans `monitoring`) comptait 4 pods `Running` et 0 PVC. Le tableau de bord Grafana s'est affiché en local. Cette installation a été retirée en fin de séance.

Le second plan a donné `No changes`. La route de charge n'a pas été désactivée séparément puisque le cluster a été détruit juste après. Les 6 ressources ont été détruites et `state list` était vide. Le coût de la séance est estimé à 0,10 € environ.

Pour la page 27, la [route de charge](../src/LoLWatch.Web/Program.cs) `/api/public/load` n'existe qu'avec `LOAD_TEST_ROUTE=true` (option `-WithLoadTest`). Elle effectue un calcul local borné, sans appel à Riot ni stockage.

### Pages 28 à 40

**Préparées et vérifiées hors ligne, à exécuter sur Kapsule.** Le [guide de séance](DEPLOIEMENT-KUBERNETES.md#procédure) donne les commandes, les durées estimées et les critères de validation.

| Pages | Préparation | Preuve à recueillir sur Kapsule |
| --- | --- | --- |
| 28–29 | Installation de `mon` et `adapt` dans `obs`, rétention de 6 h | Prometheus répond, au moins une cible Kubernetes UP, aucun PVC. |
| 30–32 | [PodMonitor](../k8s/podmonitor.yaml) et [export Grafana](../k8s/monitoring/dashboard-lol-watch.json) | Chaque relais UP, CPU par pod, débit sortant, pods API disponibles et état de collecte. |
| 33–36 | [Règle de débit](../k8s/debit.yaml) et [contrôle de l'adaptateur](../scripts/custom-metrics.ps1) | APIService disponible et valeur par pod, y compris au repos. |
| 37–39 | [HPA vidéo](../k8s/hpa-video.yaml) et [pool de 1 à 3 workers](../infra-kapsule/main.tf) | Deuxième relais demandé puis Pending, deux relais Ready sur deux workers, session maintenue. |
| 40 | Export, chronologie et procédure de nettoyage | Relevés datés, retrait des HPA, releases, CRD et namespaces du TP, plan relu, six ressources détruites et état vide. |

## Schéma d'architecture (page 3)

| Élément du schéma | Situation au 14 décembre |
| --- | --- |
| API et interface de commande | LoLWatch.Web assure la recherche Riot, la gestion des sessions et la transmission des missions. |
| Agents et parc de postes | Plusieurs postes peuvent diffuser en parallèle, avec une seule observation active par agent. Le lanceur réserve sa session dès la création. Le premier agent libre qui réclame une mission reçoit la plus ancienne demande de l’administration encore en attente. Seul l’agent titulaire reçoit l’ordre d’arrêt. |
| Sessions sur VM | Sans `DATABASE_URL`, un [fichier JSON](../src/LoLWatch.Web/Sessions/FileSessionBackend.cs) suffit pour une seule instance web. La clé spectateur reste en mémoire. |
| PostgreSQL managé | Avec `DATABASE_URL`, plusieurs pods partagent les sessions dans [PostgreSQL](../src/LoLWatch.Web/Sessions/PostgresSessionBackend.cs). Une transaction et un verrou consultatif empêchent la double remise d'une mission. Le [gestionnaire de sessions](../src/LoLWatch.Web/Sessions/SessionStore.cs) efface la clé spectateur dès la remise à l'agent. |
| Kubernetes et pods | Cluster Kapsule testé puis supprimé. Les pods de l'API, de MediaMTX et de Caddy ont fonctionné sur un worker. |
| Plusieurs relais et répartition | L’API choisit le relais prêt qui compte le moins de sessions actives. En cas d’égalité, la première adresse par ordre alphabétique l’emporte. |
| Mise à l'échelle | HPA CPU de l'API testé avec Metrics Server le 14 décembre. Le HPA vidéo via Prometheus Adapter et l'ajout de workers pour les pods en attente restent à tester sur Kapsule. |
| Supervision | Ancien tableau de bord Grafana affiché en local le 14 décembre. La [nouvelle supervision](DEPLOIEMENT-KUBERNETES.md#supervision-et-débit-des-relais) dans `obs` reste à déployer. Seule l'action `metrics` est anonyme sur le port interne 9998. |
| Favoris et commandes caméra | Non implémentés. La caméra se règle dans le jeu. |
| Lecteur mobile | Application web progressive (PWA), sans application native Android ou iOS. Le QR ouvre la page de lecture MediaMTX. Le lecteur du relais assure les échanges WHEP. |

## Vérifications transverses

| Contrôle | Résultat et limites |
| --- | --- |
| Tests .NET | **154 tests** réussis le 14 décembre avec une base PostgreSQL de test jetable, dont 6 [tests PostgreSQL](../tests/LoLWatch.Agent.Tests/PostgresSessionTests.cs) et 24 [tests de découverte des relais](../tests/LoLWatch.Agent.Tests/RelayTests.cs) et de [parcours web](../tests/LoLWatch.Agent.Tests/WebTests.cs) sur une API Kubernetes simulée. Les nouveaux tests échouaient sur le code précédent. Formatage vérifié. |
| Sessions partagées | Les tests vérifient qu'une même mission est remise une seule fois quand plusieurs pods la demandent en même temps. Ils couvrent aussi l'effacement de la clé spectateur, la remise unique de l'ordre d'arrêt et le maintien de la session au redémarrage. Les nouveaux scénarios à plusieurs agents restent à exécuter avec le fichier JSON et PostgreSQL. |
| Terraform avec fournisseur simulé | 6 tests pour la [VM](../infra/scaleway/tests/security.tftest.hcl), 8 pour [Serverless](../infra/scaleway-serverless/tests/serverless.tftest.hcl). Pour [Kapsule](../infra-kapsule/tests/kapsule.tftest.hcl), formatage vérifié, `validate` réussi et 6 tests sur 6 réussis avec Terraform 1.17.1. Le nouveau test du pool échoue sur l'ancien `main.tf`. |
| Contrôles statiques et simulations | 17 objets et deux fichiers de valeurs décodés, six panneaux JSON vérifiés, scripts analysés et scénarios PowerShell simulés. |
| [Contrôles Docker du 14 décembre](DEPLOIEMENT-KUBERNETES.md#contrôles-hors-cluster-du-14-décembre) | Helm a rendu 46 objets pour `mon` et 11 pour `adapt`, sans PVC. Sur 57 ressources, kubeconform en a validé 56 et ignoré 1 faute de schéma. Aucune invalide. Les 17 ressources de `k8s/*.yaml` sont valides. MediaMTX 1.21.3 expose `paths_outbound_bytes` sur `/metrics`. |
| Arrêt et secrets sur le poste | Arrêt local et arrêt web dans le cloud confirmés. Le poste du TP utilise la compilation du 14 décembre. Elle inclut [l'effacement du jeton OBS après l'arrêt](../src/LoLWatch.Agent/Infrastructure/ObsController.cs) et la recherche de la clé d'un ami. L'utilisateur a désactivé Smart App Control pour l'exécuter. Il peut le réactiver depuis Sécurité Windows. |
| Spectateur hors cloud | Le 14 décembre à 16 h 01, la présence du joueur en ARAM (file 450) contenait `lol.spectatorKey` (24 caractères) et `lol.gameId`. Ces champs étaient absents hors partie. Validé le 14 décembre à 16 h 29 : l'agent a lu la clé dans la présence d'un ami en partie (file 2400), lancé le jeu avec `-SpectatorKey` et `-TargetPuuid`, et la carte s'est affichée 8 s plus tard (« Replay connection ready »). À 16 h 42, en local (site et relais dans Docker, téléphone sur le même Wi-Fi), la chaîne complète a fonctionné : session web, agent, observation de l'ami, publication OBS, lecture sur le téléphone. |
| Secrets de la VM | Les secrets applicatifs sont saisis dans des invites masquées et envoyés par SSH. Ils ne passent pas par Terraform. Les journaux du client Riot peuvent contenir des arguments sensibles et ne doivent pas être partagés bruts. |
| Lecteur et interface | Vidéo et son confirmés en local sur téléphone, vidéo validée sur VM et Kapsule le 4 décembre. Lecture à refaire sur Kapsule pour la page 24. Installation de la PWA via HTTPS à tester. L'audit complet au clavier, au lecteur d'écran et au zoom reste à faire. |

## Prochaines actions

1. **Spectateur LoL.** Avec la compilation du 14 décembre, vérifier la lecture de la clé dans la présence d'un ami et l'affichage de la carte.
2. **Prochaine séance Kapsule.** Suivre le [guide Kubernetes](DEPLOIEMENT-KUBERNETES.md) pour redéployer le cluster avec l'image web mise à jour et les rôles nécessaires.
3. **Page 24.** Refaire la [lecture sur téléphone](DEPLOIEMENT-KUBERNETES.md#validation-obs-et-téléphone-page-24), puis réaliser l’[essai à deux postes](DEPLOIEMENT-KUBERNETES.md#essai-à-deux-postes). Vérifier que les deux flux restent lisibles en parallèle et que l’arrêt de l’un laisse l’autre en cours. Contrôler la répartition des sessions après l’arrivée du deuxième worker.
4. **Pages 28 à 39.** Installer `mon` et `adapt` dans `obs`. Vérifier les cibles, le tableau de bord, le débit et l'adaptateur. Activer le HPA vidéo, produire du trafic OBS avec plusieurs lecteurs et dater l'arrivée du deuxième worker.
5. **Page 40.** Exporter le tableau de bord et la chronologie, vérifier le second plan, retirer les HPA et la supervision, supprimer les namespaces, relire le plan de destruction, appliquer et contrôler l'état vide.
6. **Fin du module.** Révoquer la clé API Scaleway.

## Documents et historique

- [README et commandes principales](../README.md).
- [Changelog rétrospectif et jalons Git](../CHANGELOG.md).
- [Déploiement VM (principal)](DEPLOIEMENT-SCALEWAY.md).
- [Déploiement Kubernetes sur Kapsule](DEPLOIEMENT-KUBERNETES.md).
- [Déploiement Serverless (secondaire)](DEPLOIEMENT-SERVERLESS.md).
- [Commande web et OBS](WEB-ET-OBS.md).
- [Test sans Riot](TEST-DIFFUSION.md).
- [Dépannage et cas intermittents](DEPANNAGE.md).
