# Historique des changements

[Retour au README](README.md) · [État des validations](docs/AVANCEMENT.md) · [Journal des séances](docs/JOURNAL-DES-SEANCES.md)

Cet historique suit les changements du dépôt. Les dates ne désignent pas des versions publiées. La première entrée a été reconstituée le 6 novembre 2026 à partir des douze commits du 3 novembre et des essais consignés.

## 15 décembre 2026

### Fiabilité et lanceurs

- Caddy [sauvegarde ses certificats et ses comptes ACME](docs/DEPLOIEMENT-KUBERNETES.md#certificats-https) par IPv4 dans `lol/caddy-storage`. Un nouveau pod retrouve les fichiers de sa machine pendant la vie du cluster. La fin de séance retire le Secret après confirmation.
- [Le préfixe facultatif](docs/REPRENDRE-LE-PROJET.md#changer-le-nom-du-site) `-Domaine` permet de changer le nom du site au démarrage, à la configuration et à la mise à jour. Le remplacement du relais reste soumis au contrôle des directs.
- Les trois lanceurs `lol-watch.*` restent à la racine. Les commandes de [séance](docs/GUIDE-SEANCE.md) passent dans `seance/`. Le [menu local et les outils de développement](docs/WEB-ET-OBS.md) passent dans `dev/`. Les cinq anciens noms Windows redirigent pendant une version.

### Caméra et postes de diffusion

- Le [lanceur](docs/INSTALLATION-PROF.md#piloter-la-caméra) propose le suivi d’un champion, le cadrage, l’affichage et la lecture selon les fonctions disponibles dans le jeu. **H** affiche l’aide. **S** garde la priorité pour arrêter l’observation.
- Au démarrage, l’agent peut activer l’API locale du jeu sur Windows et macOS. Il [sauvegarde chaque fichier](docs/INSTALLATION-PROF.md#réglages-modifiés-sur-le-poste) avant sa première modification. Il poursuit l’observation même sans commande caméra.
- Le lecteur, la page du QR et les cartes d’administration partagent [les commandes caméra](docs/WEB-ET-OBS.md#caméra-partagée). Toute personne ayant le lien peut modifier le cadrage de la session.
- La file et le dernier résultat sont associés à la session dans le fichier JSON ou dans PostgreSQL. L’arrêt les efface. L’agent traite les commandes une par une, y compris pour une observation lancée depuis le site sans invite de joueur.
- L’administration présente les [postes connectés](docs/WEB-ET-OBS.md#postes-connectés), leur occupation et l’état de LoL, d’OBS et de la caméra. Une demande ciblée reste réservée au poste choisi s’il se déconnecte.
- Ajout des tests de caméra, de connexion locale au jeu, de réglages, de présence et de partage des commandes entre instances du site.

### Domaines et supervision Kapsule

- Après [le refus de certificat de Let’s Encrypt](docs/JOURNAL-DES-SEANCES.md#incident-https), le site et les relais utilisent `app-IP.sslip.io` et `video-IP.sslip.io`. Le générateur de code invité et les contrôles de démarrage utilisent le tiret.
- Le démarrage affiche les [adresses HTTPS de Grafana et Prometheus](docs/DEPLOIEMENT-KUBERNETES.md#supervision-et-débit-des-relais). Les tunnels locaux restent disponibles.
- Grafana conserve son formulaire de connexion. Caddy filtre les requêtes vers Prometheus et authentifie la consultation avec les mêmes identifiants. Le retrait de la supervision supprime le secret contenant le hachage du mot de passe.

### Mise à jour en cours de séance

- Le démarrage propose [la mise à jour](docs/DEPLOIEMENT-KUBERNETES.md#mettre-à-jour-pendant-une-séance) si le déploiement existe déjà. Cette commande publie le site du commit courant et conserve les jetons et l’échéance du code invité.
- Des empreintes par composant limitent les remplacements. L’API attend que la nouvelle instance soit disponible. Un remplacement de MediaMTX qui interromprait des flux est bloqué sans accord explicite.
- Le contrôleur du nombre de relais reste en place à mode constant. La supervision réutilise ses accès et compare séparément les valeurs Helm et le tableau de bord.

## 14 décembre 2026

### Installation, spectateur et lanceur

- Ajout de [l’installateur Windows](docs/TEST-LOCAL.md) pour l’essai sur un PC. Il prépare les services, chiffre les jetons pour le compte Windows et propose les règles locales de pare-feu.
- Adaptation au [patch 16.24](docs/DEPANNAGE.md#observation-depuis-le-patch-1624). L’agent recherche l’ami dans le client LoL et ajoute `-SpectatorKey` et `-TargetPuuid` aux arguments du lancement.
- Ajout du [lanceur invité](docs/INSTALLATION-PROF.md) et des fichiers `lol-watch.cmd`, `lol-watch.command` et `lol-watch.sh`. Le terminal annonce la préparation initiale et affiche les erreurs de compilation.
- Le panneau d’observation présente le Riot ID, l’attente, l’état et la commande d’arrêt. Les terminaux compatibles conservent le fond sombre du panneau. Des [options d’affichage](docs/INSTALLATION-PROF.md#dépannage) simplifient les cadres ou désactivent la couleur et l’animation.
- L’administration, la page du QR, le lecteur et la fenêtre de test adoptent le thème bleu nuit et or. Le lecteur met en cache les [polices Cinzel et Inter](THIRD-PARTY-NOTICES.md) et les icônes. Les états restent libellés et les QR en noir et blanc.

### Sessions et accès

- Une observation active par agent. Le lanceur réserve sa session. Les agents libres traitent les demandes non attribuées par ordre d’arrivée. L’arrêt reste réservé à l’agent titulaire.
- Chaque observation a sa propre carte. Le plafond commun de six par défaut est réglable de 1 à 50. Une nouvelle demande au-delà du plafond reçoit une réponse HTTP 409. Une demande identique retrouve sa session.
- Après un échec, seule une nouvelle observation sur le même agent empêche de redemander l’arrêt de l’ancienne sur ce poste.
- Le code invité de deuxième génération sépare la clé temporaire de celle de l’agent permanent. Sa durée par défaut est de quatre heures avec 30 min supplémentaires pour l’arrêt. Le lanceur conserve la lecture des anciens codes.
- Les [commandes Windows de séance](docs/GUIDE-SEANCE.md) regroupent les plans avec confirmation, la publication de l’image, le déploiement, la supervision et la suppression. Ajout du mode simulation et des tests de capacité, d’attribution et d’expiration.

### Déploiement et supervision

- [La séance Kapsule](docs/JOURNAL-DES-SEANCES.md#séance-du-14-décembre-2026) a conduit au passage à Kubernetes 1.37.4. Les conteneurs d’initialisation utilisent un fichier de connexion explicite avec le jeton et le certificat du compte de service.
- L’[annuaire des relais](src/LoLWatch.Web/Relays/) découvre les machines et les relais prêts à l’aide de [permissions dédiées](k8s/rbac.yaml). Il sélectionne un relais selon sa charge puis son adresse. La session conserve cette adresse pour OBS, la lecture et le QR.
- Caddy rejoint uniquement MediaMTX sur la même machine. Le lecteur et sa politique de sécurité acceptent les origines découvertes. Les [tests de découverte](tests/LoLWatch.Agent.Tests/RelayTests.cs) et [parcours web](tests/LoLWatch.Agent.Tests/WebTests.cs) simulent l’API Kubernetes.
- La première installation de Prometheus et Grafana utilisait deux paquets indépendants, des annotations sur le relais et un tableau local pour la charge k6. Le premier rendu Helm comptait 19 ressources valides sans demande de volume persistant.
- Pour les pages 28 à 40, les installations `mon` et `adapt` dans l’espace `obs` remplacent cette première configuration. Le [PodMonitor](k8s/podmonitor.yaml) collecte les mesures internes sur 9998. L’authentification de MediaMTX exclut uniquement l’action de mesure.
- Ajout de la [règle de débit](k8s/debit.yaml), du [tableau à six panneaux](k8s/monitoring/dashboard-lol-watch.json) et du [contrôleur vidéo](k8s/hpa-video.yaml). Celui-ci vise 4 Mbit/s en moyenne par relais, avec un à trois relais et sans réduction automatique. Le groupe peut compter jusqu’à trois machines.
- Ajout du mode test OBS sur Kapsule et de la relecture des plans enregistrés. Les [contrôles hors cluster](docs/JOURNAL-DES-SEANCES.md#contrôles-hors-cluster-du-14-décembre) distinguent les rendus de supervision des essais sur le terrain.

## 4 décembre 2026

### Kubernetes et PostgreSQL

- Ajout du [module Kapsule](infra-kapsule/main.tf) et des [manifestes](k8s/). Le premier déploiement utilisait un réseau privé, Kubernetes 1.37.2, une machine DEV1-M, PostgreSQL 16 et un registre privé. L’image portait l’étiquette `tp1`.
- Le [client Kubernetes](scripts/kubectl.ps1) s’exécute dans Docker. Le [script de configuration](scripts/configure-k8s.ps1) relève l’adresse de la machine, crée les paramètres et les accès puis déploie l’API, MediaMTX et Caddy.
- Terraform ajoute les règles du pare-feu. Caddy sert le site et la négociation vidéo en HTTPS. Le [premier essai](docs/JOURNAL-DES-SEANCES.md#séance-du-4-décembre-2026) employait un seul relais fixe.
- Avec `DATABASE_URL`, les instances de l’API partagent les sessions dans PostgreSQL. Une transaction avec verrou coordonne la remise des missions. L’API efface la clé spectateur lors de cette remise. La VM garde le stockage fichier.
- Préparation du [contrôleur de charge de l’API](k8s/hpa-api.yaml), de la route facultative `/api/public/load`, du [scénario k6](k6/charge.js) et du [suivi horodaté](scripts/watch-hpa.ps1). La route de charge effectue un calcul borné sans appel à Riot ni stockage.

### Machine virtuelle, conteneur web et poste Windows

- Sur la [machine virtuelle](docs/DEPLOIEMENT-SCALEWAY.md), un disque local de 40 Go remplace le disque externe de 20 Go. Le mécanisme de démarrage cloud-init installe la clé SSH publique. Ces deux changements tiennent compte des droits du projet utilisé pendant le cours.
- Le [lanceur Terraform](scripts/terraform-scaleway.ps1) remplace le premier script Serverless. Il accepte les modules VM, Serverless et Kapsule. Il transmet les clés par l’entrée standard du conteneur et exige un fichier de plan pour appliquer les changements.
- Le [script de configuration de la VM](scripts/configure-cloud.ps1) corrige la résolution du chemin SSH et le traitement des guillemets et fins de ligne sous Windows PowerShell 5.1. Il vérifie la présence des quatre valeurs avant de conserver le fichier distant.
- La [variante Serverless](docs/DEPLOIEMENT-SERVERLESS.md) regroupe registre, espace de noms et conteneur web en deux phases. Ajustement de la mémoire à la valeur arrondie par le fournisseur. Les secrets applicatifs de cette variante peuvent être présents dans les plans et l’état.
- Les lanceurs de développement Windows utilisent `UseAppHost=false` pour éviter le blocage de l’exécutable hôte. L’[agent](src/LoLWatch.Agent/Infrastructure/ObsController.cs) efface le jeton de publication du profil OBS à l’arrêt. Avec la compilation du 1er décembre utilisée pendant les travaux pratiques, cet effacement était manuel.
- Les suites .NET ont compté successivement 118, 123 puis 130 tests. Les [résultats du 4 décembre](docs/JOURNAL-DES-SEANCES.md#vérifié-hors-ligne-4-décembre-2026) donnent le périmètre des vérifications PostgreSQL.

## 1er décembre 2026

Premier essai du registre et de Serverless Containers. L’équipe a publié l’image et préparé un plan du conteneur. Elle a importé les deux espaces de noms avant de les supprimer. Voir les [archives de la variante](docs/DEPLOIEMENT-SERVERLESS.md#archives-des-séances-serverless).

## 6 novembre 2026

### Arrêt ciblé sous Windows

- Séparation du spectateur natif et du mode Watch lancé par l’agent. Pour Watch, rapprochement du chemin, du processus parent, de la date de création et des arguments de la partie. Si Windows masque les arguments, un seul journal de lancement récent doit correspondre.
- Lecture des métadonnées avec des droits limités. Demande de fermeture de la fenêtre, nouvelle vérification avant toute terminaison ciblée, puis attente du retour du client LoL à l’accueil.
- Protection des arguments sensibles dans les erreurs. Conservation de l’appartenance à la session après un échec d’arrêt pour permettre une nouvelle demande explicite.
- Documentation du [chargement intermittent](docs/DEPANNAGE.md#chargement-spectateur-intermittent). Deux essais de la même partie ont donné des résultats différents. Aucun lancement automatique supplémentaire n’a été ajouté.

### Préparation de la machine virtuelle

- Choix initial d’une DEV1-M avec disque SBS de 20 Go, 5 000 opérations par seconde et suppression liée à la machine. Ajout d’une clé SSH gérée par le service d’identité. Ces choix de disque et de clé ont changé le 4 décembre.
- Projet, organisation, équipe et zone explicites. Noms et étiquettes propres à l’équipe. Séparation du fournisseur Terraform et du fichier cloud-init. Vérification du chemin de clé publique et du rendu de configuration avec des données fictives.
- Ajout des sorties `web_url` et `mediamtx_base_url` en complément des anciennes sorties. Exclusion des fichiers d’environnement et de sessions de l’archive des sources. Passage de quatre à six tests avec un fournisseur simulé.
- L’analyse des supports de cours a séparé le premier périmètre de la cible à plusieurs machines. Cinq groupes de changements ont couvert le correctif, les tests, les protections de déploiement et la documentation.

## 3 novembre 2026

- Première solution C# et .NET 10 avec bibliothèque partagée, agent Windows et serveur ASP.NET Core. Versions verrouillées, exclusions des accès, données locales, états Terraform et fichiers générés.
- Recherche du joueur et de sa partie active sur EUW. Lecture du fichier d’accès du client LoL et lancement du spectateur selon les arguments du cours. Prise en compte de l’état Watch même lorsque le client semble au repos.
- Commande d’OBS par WebSocket authentifié. Profil de diffusion dédié, vérification de la scène, publication WHIP et confirmation de l’arrêt.
- Sessions identifiées, création répétable sans doublon, fichier JSON, missions authentifiées et arrêt lié à l’instance de l’agent.
- Administration web, QR généré localement, lecteur WebRTC et application web progressive. Le lecteur refuse les sessions terminées ou en échec. Il ne choisit aucun flux par défaut et ne met en cache ni réponse API ni vidéo.
- Mode de test avec une fenêtre animée et une tonalité facultative. Ajout du fichier de construction, de Compose pour le site et le relais, de Caddy pour HTTPS et des premiers fichiers Terraform.
- Premiers tests des règles métier, clients, missions, sessions et permissions. Guides de lancement, de test et de déploiement.
