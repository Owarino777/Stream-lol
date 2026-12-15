# Journal des séances

[Retour au README](../README.md) · [État du projet](AVANCEMENT.md) · [Guide de séance](GUIDE-SEANCE.md) · [Cours Kubernetes](DEPLOIEMENT-KUBERNETES.md)

Les dates ci-dessous décrivent les conditions de chaque essai. Les domaines, les versions et les commandes de l’époque peuvent différer de ceux du [guide de reprise](REPRENDRE-LE-PROJET.md).
Les heures sont celles de Paris. Les numéros de page renvoient au support « infra 3 - K8S ».

## Séance du 4 décembre 2026

### Kapsule, pages 19 à 23

| Étape | Observation |
| --- | --- |
| Premier plan | L’enseignant a validé cinq créations. Réseau privé, cluster Kubernetes 1.37.2, pool d’un nœud DEV1-M, PostgreSQL 16 et registre privé. |
| Création | Cinq ressources créées en 4 min 30 s. Nœud prêt (`Ready`) avec une IPv4 publique. |
| Déploiement | Image `lol-watch-web:tp1` publiée. `configure-k8s.ps1` a appliqué l’espace de noms, les paramètres, les secrets et les manifestes. Les pods `api`, `mediamtx` et `caddy` étaient en cours d’exécution (`Running`). |
| Pare-feu | Le groupe de sécurité bloquait le trafic entrant et empêchait Let’s Encrypt de délivrer les certificats. Terraform a ajouté une sixième ressource pour ouvrir TCP 80, 443, 8189 et 30080, ainsi qu’UDP 8189. |
| Accès | Certificats obtenus pour les anciens domaines `app.IP.sslip.io` et `video.IP.sslip.io`. Réponse HTTP 200 sur le port 30080. |
| Vidéo | L’enseignant a lu la vidéo sur téléphone après avoir scanné le QR. Un seul relais fixe servait le flux. |
| Persistance (page 22) | Suppression du pod API pendant la diffusion. Après « Serveur indisponible », l’agent a confirmé « stop acceptée » pour la même session, retrouvée dans PostgreSQL. |
| Suppression | Plan de six suppressions relu. Six ressources détruites. Liste des ressources de l’état Terraform vide. Suppression du fichier d’accès au cluster, des plans et de la sauvegarde de l’état. Déconnexion du registre. |

Le temps a manqué pour le second plan de contrôle et les exercices d’ajustement automatique du nombre de pods et de charge des pages 26 et 27.

### Constaté en séance le 4 décembre 2026

- Le service de base de données a accepté `PostgreSQL-16`. Les ports liés aux nœuds (`hostPort`) ont fonctionné avec Cilium.
- Terraform a appliqué les ouvertures de ports via `scaleway_instance_security_group_rules.workers`. Elles expliquent l’écart entre les cinq créations initiales et les six suppressions.
- L’état Terraform local contenait aussi les accès administrateur au cluster. Le fichier `.tools\kubeconfig-lol.yaml` pouvait donc être extrait sans passer par la console.

### Vérifié hors ligne (4 décembre 2026)

- 130 tests .NET réussis, dont six sur PostgreSQL 17. Quatre clients en parallèle ont simulé des pods. Une seule remise de chaque mission et de l’ordre d’arrêt, effacement de la clé après remise et maintien de la session au redémarrage.
- Deux conteneurs web sur la même base. Le premier a créé une session. Le second a obtenu la mission. La réclamation suivante était vide. L’état et l’autorisation de lecture étaient partagés, y compris après redémarrage.
- Vérification du formatage et de la configuration Terraform. Six tests simulés sur le cluster, le nœud, la base privée, le registre privé, les ports et le refus d’un mot de passe faible. Transport du mot de passe essayé avec des valeurs fictives à la planification et à l’application.
- Huit ressources Kubernetes acceptées par le validateur de manifestes kubeconform.
- Route de charge absente par défaut et disponible sans limitation de débit une fois activée. Environ 35 ms de calcul sur un processeur. Essai k6 local de 10 s avec 277 requêtes réussies sur 277 et processeur saturé.

## Séance du 14 décembre 2026

### Kapsule, de 13 h 55 à 15 h 55, pages 19 à 27

Le coût estimé de cet essai était d’environ 0,10 €. Cette estimation historique ne permet pas de calculer le tarif d’une nouvelle séance.

| Étape | Observation |
| --- | --- |
| Version | Scaleway a refusé Kubernetes 1.37.2 et proposé 1.35.12, 1.36.8 et 1.37.4. L’équipe a retenu 1.37.4. |
| Création | D’abord trois ressources (réseau privé, registre, PostgreSQL), puis trois après correction de la version (cluster, pool et règles du pare-feu). Nœud DEV1-M prêt. Fichier d’accès au cluster extrait de l’état local. |
| Initialisation | Dans les conteneurs d’initialisation de MediaMTX et de Caddy, `kubectl` 1.37 de l’image `alpine/k8s` contactait `localhost:8080`. Un fichier de connexion explicite a résolu l’échec. Il référence le jeton et le certificat du compte de service sans les recopier. Les trois pods sont passés à `Ready`. |
| Découverte | L’API a renvoyé un relais dans `/api/public/config`. Les certificats du site et de la vidéo étaient valides. La politique de sécurité du navigateur autorisait le relais dans `frame-src`. |
| Vidéo (page 24) | Trois publications OBS en H.264 et Opus ont atteint MediaMTX via Caddy sur `video.IP.sslip.io`. La lecture sur téléphone n’a pas été confirmée sur ce cluster. Le lancement du spectateur LoL échouait depuis le [patch 16.24](DEPANNAGE.md). |
| Supervision | Ancienne installation `prometheus` et `grafana` dans l’espace de noms `monitoring`. Quatre pods en cours d’exécution, aucune demande de volume persistant (PVC). Tableau de bord Grafana affiché en local. Installation retirée en fin de séance. |
| API (page 26) | Metrics Server répondait. Le contrôleur du nombre de pods (HPA) a mesuré 249 % de la demande de processeur pour une cible de 60 %. Le démarrage de .NET a suffi pour passer à cinq, puis à six pods avant le test de charge. |
| Charge (page 27) | De 15 h 30 à 15 h 34 min 30 s environ, k6 1.4.2 a envoyé 2 883 requêtes à `/api/public/load`, sans échec. Médiane de 719 ms et 95ᵉ percentile de 2,2 s. Les trois processeurs virtuels du nœud étaient saturés. Le HPA indiquait 409 à 443 % sur six pods, son maximum. |
| Second plan | Terraform a indiqué `No changes`. |
| Suppression | Le cluster a été détruit juste après l’essai, sans désactivation séparée de la route de charge. Six ressources détruites, état Terraform vide. Déconnexion du registre et suppression du fichier d’accès au cluster, des plans et de la sauvegarde de l’état. |

### Relevés du HPA le 14 décembre

Le [script de suivi](../scripts/watch-hpa.ps1) a enregistré les mesures suivantes. Les pourcentages expriment la consommation moyenne du processeur par rapport à la demande des pods.

| Heure | Observation |
| --- | --- |
| 15 h 29 min 11 s | Avant k6, six pods à 23 %. |
| 15 h 31 min 21 s | Pendant k6, six pods à 438 %. |
| 15 h 34 min 38 s | Après k6, retour à 21 %. |
| 15 h 39 min 49 s | Trois pods. |
| 15 h 42 min 42 s | Deux pods. |
| 15 h 47 min 20 s | Un pod prêt. |

Le retour au minimum a pris environ 13 min après la fin de k6. La réduction s’est faite par paliers, avec une fenêtre de stabilisation de 5 min.

### Observation locale de l’ami

- À 16 h 01, la présence d’un joueur en ARAM (file 450) contenait `lol.spectatorKey` (24 caractères) et `lol.gameId`. Hors partie, ces deux champs étaient absents.
- À 16 h 29, l’agent a lu la clé dans la présence d’un ami en partie (file 2400). Il a lancé le jeu avec les arguments `-SpectatorKey` et `-TargetPuuid`. La carte s’est affichée huit secondes plus tard (« Replay connection ready »).
- À 16 h 42, la chaîne complète a fonctionné sur le réseau local. Le site et le relais tournaient dans Docker. L’agent a ouvert la partie de l’ami, OBS a publié la vidéo et le téléphone l’a lue sur le même Wi-Fi.
- L’essai de l’installeur sur ce poste a couvert les prérequis, la construction, le chiffrement des jetons, le démarrage en mode test et la désinstallation.

### Contrôles hors cluster du 14 décembre

Ces contrôles s’appliquent aux fichiers de cette date. La supervision des pages 28 à 40 a été préparée après la séance. Elle utilisait les composants `mon` et `adapt` dans le nouvel espace `obs`.

| Contrôle | Résultat consigné |
| --- | --- |
| .NET et découverte de relais | 154 tests réussis avec PostgreSQL de test et une API Kubernetes simulée. Formatage vérifié. |
| Helm, `mon` (kube-prometheus-stack 96.2.1) | 46 objets, aucun PVC. |
| Helm, `adapt` (prometheus-adapter 5.4.4) | 11 objets, aucun PVC. |
| kubeconform sur le rendu Helm | 57 ressources, dont 56 valides et une ignorée faute de schéma. Aucune invalide. |
| kubeconform sur `k8s/*.yaml` | 17 ressources valides sur 17, y compris le PodMonitor, la PrometheusRule et les deux HPA. |
| MediaMTX 1.21.3 en local | `/metrics` exposait `paths_inbound_bytes`, `paths_outbound_bytes`, `paths_bytes_received` et `paths_bytes_sent`. |
| Terraform 1.17.1 | Validation réussie. Six tests simulés réussis sur six. Le nouveau test du pool échouait sur l’ancien `main.tf`. |

## Séance du 15 décembre 2026

### Incident HTTPS

D’après l’[historique des changements](../CHANGELOG.md), le contrôle HTTPS du démarrage échouait. Caddy recevait une réponse HTTP 429 de Let’s Encrypt pour `app.IP.sslip.io`. Des créations successives avaient réutilisé la même adresse publique. Le journal de l’époque indique une limite atteinte de cinq certificats pour le même nom sur sept jours.

Les noms du site et de la vidéo sont passés à `app-IP.sslip.io` et `video-IP.sslip.io`. Les points entre les quatre nombres de l’adresse restent en place. Lors de cet essai, le remplacement d’un pod Caddy effaçait ses certificats. La [sauvegarde dans le cluster](DEPLOIEMENT-KUBERNETES.md#certificats-https) a été ajoutée depuis. Sa validation en séance reste à faire.

### Modifications enregistrées dans Git

Les heures indiquent l’enregistrement du code. Elles ne datent pas des essais sur le terrain.

| Heure | Commit | Changement |
| --- | --- | --- |
| 10 h 34 | `0678332` | Domaines avec tiret dans la configuration, le code invité et les contrôles du démarrage. |
| 10 h 58 | `e2826d5` | Commandes de caméra au clavier dans le lanceur. Activation de l’interface locale du jeu sur Windows et macOS, avec sauvegarde avant modification. |
| 11 h 24 | `039498d` | Commandes partagées depuis le lecteur et la page du QR. Les personnes qui ont le lien peuvent modifier le même cadrage. |
| 11 h 59 | `c0eac11` | Accès HTTPS à Grafana et Prometheus sur les domaines avec tiret. Caddy protège la consultation de Prometheus. |
| 12 h 17 | `6079eec` | Mise à jour conçue pour conserver les diffusions. Remplacement progressif de l’API, comparaison par composant, maintien des accès et blocage du remplacement d’un relais en cours d’utilisation sans accord explicite. |
| 13 h 37 | `2c24523` | Affichage et choix des postes dans l’administration. Caméra sur les cartes et pour les observations lancées depuis le site, y compris sans invite dans le terminal. |

Ces sources ne consignent ni une nouvelle lecture complète après l’incident, ni un essai de mise à jour en pleine diffusion sur Kapsule, ni un bilan de destruction du 15. Pour distinguer les essais réalisés des vérifications à reprendre, consultez l’[état du projet](AVANCEMENT.md).
