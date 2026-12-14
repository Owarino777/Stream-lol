# État du projet et critères de validation

Dernière mise à jour : 14 décembre 2026. Ce suivi ne constitue pas une déclaration de conformité RGAA ou Opquast.

## Résultat actuel

Le 4 décembre, l'enseignant a validé la lecture vidéo sur téléphone après scan du QR code lors des deux TP, d'abord sur la **VM Scaleway** puis sur **Kubernetes Kapsule**. Le bouton **Arrêter** a été confirmé sur la VM. Sur Kapsule, la session a été retrouvée après le remplacement du pod de l'API en pleine diffusion.

Les ressources des trois déploiements ont été supprimées et les états Terraform étaient vides. Le second plan a donné `No changes` pour la VM et la variante Serverless. Sur Kapsule, la sélection d'un relais parmi plusieurs workers, le second plan et l'essai de mise à l'échelle sous charge restent à valider.

## Premier support — infra.pdf

| Pages | Exigence | État | Preuve ou limite |
| --- | --- | --- | --- |
| 4 | OBS → conteneur MediaMTX, WHIP et lecteur WebRTC sur mobile | Validé en local | L'utilisateur a confirmé vidéo et son sur son téléphone. |
| 5–6 | Recherche Riot ID → PUUID → partie active EUW | Validé | Recherche réelle puis ouverture de la partie. Les clés restent masquées. |
| 6 | Lancer l'observation depuis l'agent | Validé avec réserve | Une vraie partie a été affichée. Le [chargement spectateur](DEPANNAGE.md#chargement-spectateur-intermittent) échoue parfois à la première tentative. |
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

## Troisième support — infra 3 - K8S (pages 18 à 27)

Les **pages 19 à 23 ont été réalisées le 4 décembre 2026**. Le [compte rendu Kubernetes](DEPLOIEMENT-KUBERNETES.md#séance-du-4-décembre-2026) ne détaille pas d'étape distincte pour les pages 18 et 25.

| Page | Travail demandé | État et preuve |
| --- | --- | --- |
| 19 | Réseau privé, cluster et pool de workers | [Kapsule 1.37.2](../infra-kapsule/main.tf) déployé avec un seul worker DEV1-M, passé à l'état `Ready`. |
| 20 | Accès au cluster et registre privé | Accès par [kubectl.ps1](../scripts/kubectl.ps1) et image `lol-watch-web:tp1` poussée dans le registre privé. |
| 21 | Déploiement de l'API | Le [pod de l'API](../k8s/api.yaml) a démarré avec les paramètres et secrets fournis par [configure-k8s.ps1](../scripts/configure-k8s.ps1). |
| 22 | NodePort et persistance des sessions | Réponse HTTP 200 sur le port 30080. Après suppression du pod de l'API pendant la diffusion, l'agent a signalé « Serveur indisponible », puis `stop acceptée` pour **la même session**, retrouvée dans PostgreSQL 16 managé sur le réseau privé. |
| 23 | Premier relais vidéo | [MediaMTX](../k8s/mediamtx.yaml) et [Caddy](../k8s/caddy.yaml) déployés. HTTPS pour le web et la signalisation. L'enseignant a validé la lecture vidéo sur téléphone par QR code. |
| 24 | Un relais par worker, choisi par l'API | **Implémentée, à valider en séance.** [Découverte des relais prêts](DEPLOIEMENT-KUBERNETES.md#un-relais-par-worker-page-24), choix par charge et adresse conservée pour WHIP, WHEP et le QR. À valider sur le worker unique du pool validé par l'enseignant ; un second worker seulement s'il le demande. |
| 26 | Mise à l'échelle des pods de l'API selon le CPU | **Préparée, jamais exécutée sur Kapsule.** Le [HPA](../k8s/hpa-api.yaml) (Horizontal Pod Autoscaler) prévoit de 1 à 6 pods avec une cible de 60 % de la demande CPU. |
| 27 | Test de charge k6 et observations datées | **Préparé, jamais exécuté sur Kapsule.** [Scénario k6](../k6/charge.js), [lanceur](../scripts/k6.ps1) et [suivi du HPA](../scripts/watch-hpa.ps1) disponibles. Seul un essai k6 de 10 secondes a été effectué en local. |

L'enseignant a validé le plan initial de 5 ressources. Terraform a ensuite ajouté les règles du pare-feu du worker (TCP 80, 443, 8189 et 30080, UDP 8189). Le second plan de contrôle `No changes` **n'a pas été effectué** sur ce cluster. Le plan de suppression a été relu, les 6 ressources ont été détruites et `state list` était vide.

Pour la page 27, la [route de charge](../src/LoLWatch.Web/Program.cs) `/api/public/load` n'existe qu'avec `LOAD_TEST_ROUTE=true` (option `-WithLoadTest`). Elle effectue un calcul local borné, sans appel à Riot ni stockage.

## Schéma d'architecture (page 3)

| Élément du schéma | Situation au 14 décembre |
| --- | --- |
| API et interface de commande | LoLWatch.Web assure la recherche Riot, la gestion des sessions et la transmission des missions. |
| Agent Windows et parc de postes | LoLWatch.Agent lance l'observation et pilote OBS sur un seul poste. Aucun registre de disponibilité ni mécanisme d'affectation à plusieurs PC. |
| Sessions sur VM | Sans `DATABASE_URL`, un [fichier JSON](../src/LoLWatch.Web/Sessions/FileSessionBackend.cs) suffit pour une seule instance web. La clé spectateur reste en mémoire. |
| PostgreSQL managé | Avec `DATABASE_URL`, plusieurs pods partagent les sessions dans [PostgreSQL](../src/LoLWatch.Web/Sessions/PostgresSessionBackend.cs). Une transaction et un verrou consultatif empêchent la double remise d'une mission. Le [gestionnaire de sessions](../src/LoLWatch.Web/Sessions/SessionStore.cs) efface la clé spectateur dès la remise à l'agent. |
| Kubernetes et pods | Cluster Kapsule testé puis supprimé. Les pods de l'API, de MediaMTX et de Caddy ont fonctionné sur un worker. |
| Plusieurs relais et répartition | L'API choisit le relais prêt le moins occupé. Avec un seul poste disponible, les relais sont normalement à égalité lors d'une nouvelle réservation. La première adresse par ordre alphabétique l'emporte. |
| Mise à l'échelle | HPA CPU de l'API préparé. La mise à l'échelle selon le trafic réseau et l'ajout de workers ne sont pas implémentés. |
| Supervision | **Préparée, jamais exécutée.** [Prometheus et Grafana](DEPLOIEMENT-KUBERNETES.md#supervision--prometheus-et-grafana) avec Helm, sans PVC. Tableau de bord de l'API et du HPA, accès local uniquement. Les métriques de MediaMTX (port 9998, interne au cluster) sont collectées sans authentification. Aucun adaptateur de métriques déployé. |
| Favoris et commandes caméra | Non implémentés. La caméra se règle dans le jeu. |
| Lecteur mobile | Application web progressive (PWA), sans application native Android ou iOS. Le QR ouvre la page de lecture MediaMTX. Le lecteur du relais assure les échanges WHEP. |

## Vérifications transverses

| Contrôle | Résultat et limites |
| --- | --- |
| Tests .NET | **154 tests** réussis le 14 décembre avec une base PostgreSQL de test jetable, dont 6 [tests PostgreSQL](../tests/LoLWatch.Agent.Tests/PostgresSessionTests.cs) et 24 [tests de découverte des relais](../tests/LoLWatch.Agent.Tests/RelayTests.cs) et de [parcours web](../tests/LoLWatch.Agent.Tests/WebTests.cs) sur une API Kubernetes simulée. Les nouveaux tests échouaient sur le code précédent. Formatage vérifié. |
| Sessions partagées | Les tests vérifient qu'une seule mission est remise quand plusieurs pods la demandent en même temps. Ils couvrent aussi l'effacement de la clé spectateur, la remise unique de l'ordre d'arrêt et le maintien de la session au redémarrage. |
| Terraform avec fournisseur simulé | 6 tests pour la [VM](../infra/scaleway/tests/security.tftest.hcl), 8 pour [Serverless](../infra/scaleway-serverless/tests/serverless.tftest.hcl) et 6 pour [Kapsule](../infra-kapsule/tests/kapsule.tftest.hcl). Le contrôle de dérive du cluster reste à faire. |
| Manifestes Kubernetes | kubeconform : 14 ressources valides le 14 décembre ; `helm template` de la supervision : 19 ressources valides, aucun PVC. Les nouveaux droits, les configurations générées par worker et le HPA sous charge restent à vérifier sur Kapsule. |
| Arrêt et secrets sur le poste | Arrêt local et arrêt web dans le cloud confirmés. Le [correctif d'effacement du jeton OBS](../src/LoLWatch.Agent/Infrastructure/ObsController.cs) est dans le dépôt. Smart App Control bloque les nouvelles compilations sur le poste, qui utilise encore celle du 1er décembre. |
| Secrets de la VM | Les secrets applicatifs sont saisis dans des invites masquées et envoyés par SSH. Ils ne passent pas par Terraform. Les journaux du client Riot peuvent contenir des arguments sensibles et ne doivent pas être partagés bruts. |
| Lecteur et interface | Vidéo et son confirmés en local sur téléphone, vidéo validée sur VM et Kapsule. Installation de la PWA via HTTPS à tester. L'audit complet au clavier, au lecteur d'écran et au zoom reste à faire. |

## Prochaines actions

1. **Prochaine séance Kapsule.** Suivre le [guide Kubernetes](DEPLOIEMENT-KUBERNETES.md) pour redéployer le cluster avec l'image web mise à jour et les rôles nécessaires.
2. **Page 24.** Vérifier [la publication OBS et la lecture sur téléphone](DEPLOIEMENT-KUBERNETES.md#validation-obs-et-téléphone-page-24) sur le même worker. Après l'arrêt de la diffusion, installer la supervision et ouvrir Grafana.
3. **Pages 26 et 27.** Vérifier les métriques CPU, activer le HPA et la route de charge avec `-WithAutoscaling -WithLoadTest`, puis démarrer le suivi du HPA avant de lancer k6 avec Grafana ouvert. Consigner deux observations datées, pendant et après la charge, et mesurer le délai de retour à un seul pod. Désactiver ensuite la route de charge.
4. **Fin de séance.** Relancer le plan Terraform et conserver le résultat attendu (`No changes`). Retirer la supervision, relire le plan de suppression, supprimer les ressources de l'équipe et vérifier que `state list` est vide.
5. **Après chaque diffusion sur le poste du TP**, effacer manuellement le jeton de publication du profil OBS « LoL Watch » tant que la compilation du 1er décembre est utilisée.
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
