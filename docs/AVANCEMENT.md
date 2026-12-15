# État du projet au 15 décembre 2026

[Retour au README](../README.md) · [Guide de reprise](REPRENDRE-LE-PROJET.md) · [Journal des séances](JOURNAL-DES-SEANCES.md) · [Historique du code](../CHANGELOG.md)

Les séances du cours sont terminées. Ce document centralise les validations. Chaque résultat concerne la configuration et la version essayées à la date indiquée.

**Le parcours le mieux documenté pour reprendre le projet est l’essai local sous Windows.** Le 14 décembre, un téléphone a lu la partie d’un ami sur le même Wi-Fi. Le 4 décembre, l’enseignant a aussi validé une lecture mobile sur la machine virtuelle puis sur Kapsule avec un relais fixe.

**La chaîne Kapsule actuelle reste à valider de bout en bout.** Le 15 décembre, la délivrance d’un certificat a échoué. La [restauration du stockage HTTPS](DEPLOIEMENT-KUBERNETES.md#certificats-https) et le changement de domaine ont été testés hors ligne. Leur fonctionnement sur le cluster, les commandes caméra et la mise à jour en cours de diffusion restent à vérifier en séance.

## Résultats sur le poste et sur téléphone

Les numéros de page suivent le premier support de cours, `infra.pdf`.

| Date en 2026 | Parcours | Résultat observé |
| --- | --- | --- |
| 3 novembre | Vidéo de test, page 4 | OBS 33.0.1 et MediaMTX. Chrome au format 390 × 844 a décodé une vidéo 1280 × 720 avec un signal audio. QR, vidéo, son et arrêt ensuite confirmés sur téléphone physique. |
| 3 novembre | Recherche et observation, pages 5 à 8 | Recherche Riot ID, identification du joueur et partie active EUW. Lancement par le site et l’agent, capture OBS et lecture d’une vraie partie sur téléphone. Profil réglé sur 720p, 30 images/s et 4 000 kbit/s. |
| 6 novembre | Arrêt du spectateur, page 6 | Sous Windows, le choix **3** a fermé le spectateur lancé par le même agent et laissé le client ouvert. Retour à l’accueil puis nouveau cycle confirmé. Un [incident de chargement intermittent](DEPANNAGE.md#chargement-spectateur-intermittent) a aussi été constaté. Sa cause reste inconnue. |
| 14 décembre, 16 h 01 à 16 h 29 | Adaptation au patch 16.24 | Présence de la clé de spectateur d’un ami en partie. L’agent a ajouté les deux arguments attendus par le jeu. Carte visible huit secondes après le lancement. |
| 14 décembre, 16 h 42 | [Essai local](JOURNAL-DES-SEANCES.md#observation-locale-de-lami) | Site et relais locaux, observation d’un ami sous Windows, publication OBS et lecture sur téléphone par Wi-Fi. Ce résultat est postérieur à l’échec du début d’après-midi sur Kapsule. |
| 14 décembre | Installateur Windows | Contrôle des prérequis, construction, jetons chiffrés, démarrage du mode test et désinstallation. Le poste du cours a utilisé une compilation autorisée après désactivation locale de Smart App Control. Les scripts ne modifient pas cette protection. |

Les pages 9 et 10 introduisent Terraform. La réalisation de l’exemple Nginx n’est pas documentée. La page 11 correspond au déploiement sur machine virtuelle ci-dessous.

## Résultats sur Scaleway

| Date en 2026 | Configuration | Validation et limites |
| --- | --- | --- |
| 1er décembre | [Serverless, premier essai](DEPLOIEMENT-SERVERLESS.md#1er-décembre-2026) | Registre et espace de noms créés, image publiée. Plan du conteneur web préparé sans application. Deux espaces de noms supprimés, état vide. |
| 4 décembre | [Machine virtuelle, pages 11 à 18](DEPLOIEMENT-SCALEWAY.md#séance-du-4-décembre-2026--tp-réalisé) | Plan relu par l’enseignant, disque local et installation de la clé SSH au démarrage. Site HTTPS, réponse 200 sur `/health`, QR lu en réseau mobile et bouton **Arrêter** confirmé. Second plan sans changement. Trois ressources supprimées, état vide. |
| 4 décembre | [Serverless en deux phases](DEPLOIEMENT-SERVERLESS.md#4-décembre-2026) | Site, agent, lancement du spectateur et réception de l’arrêt vérifiés. Aucune vidéo sans relais externe. Second plan sans changement après correction de la mémoire. Trois ressources supprimées, état vide. |
| 4 décembre | [Kapsule, pages 19 à 23](JOURNAL-DES-SEANCES.md#séance-du-4-décembre-2026) | Kubernetes 1.37.2, registre privé, API, PostgreSQL 16 privé, Caddy et un relais fixe. Lecture mobile par QR. Même session retrouvée après remplacement du pod de l’API, arrêt accepté. Aucun second plan ce jour-là. Six ressources supprimées, état vide. |
| 14 décembre | [Kapsule, pages 19 à 24](JOURNAL-DES-SEANCES.md#séance-du-14-décembre-2026) | Après refus de la version précédente, déploiement en 1.37.4 avec une machine DEV1-M. Un relais découvert et trois publications OBS reçues. La lecture mobile via ce relais n’a pas été confirmée. |
| 14 décembre | [Kapsule, pages 26 et 27](JOURNAL-DES-SEANCES.md#relevés-du-hpa-le-14-décembre) | L’ajustement automatique de l’API selon le processeur (HPA) avait déjà atteint six pods avant la charge k6. 2 883 requêtes sans échec, médiane de 719 ms, 95ᵉ percentile de 2,2 s. Retour à un pod environ 13 min après la charge. |
| 14 décembre | Supervision et fermeture | Ancienne installation Grafana et Prometheus dans `monitoring`, tableau affiché localement, puis retrait. Second plan Kapsule sans changement. Six ressources supprimées, état vide. |
| 15 décembre | [Démarrage Kapsule](JOURNAL-DES-SEANCES.md#séance-du-15-décembre-2026) | Réponse HTTP 429 de Let’s Encrypt sur l’ancien nom à points. Passage aux noms avec tiret. Les pièces disponibles ne confirment ni un nouveau cycle complet ni la suppression des ressources ce jour-là. |

Le support « infra 3 - K8S » ne donne lieu à aucun essai distinct consigné pour les pages 18 et 25. **La facturation à zéro reste à contrôler dans le compte concerné.** Un état Terraform vide prouve uniquement l’absence de ressources inscrites dans cet état. [Procédure de contrôle](REPRENDRE-LE-PROJET.md#contrôler-la-facturation).

## Vérifications techniques déjà consignées

| Date en 2026 | Périmètre | Preuve et portée |
| --- | --- | --- |
| 3 et 6 novembre | .NET | 86 tests réussis sur l’archive initiale, puis 118 en configuration Debug. |
| 4 décembre | .NET et persistance | 130 tests réussis, dont six sur PostgreSQL 17. Remise unique des missions en concurrence, retrait de la clé et continuité après redémarrage. État et accès partagés entre deux serveurs web. |
| 4 décembre | Terraform | Six tests simulés pour la VM, huit pour Serverless et six pour Kapsule. Les simulations ne vérifient pas les droits du compte. |
| 14 décembre | .NET et relais | 154 tests réussis avec PostgreSQL, dont six tests de persistance et 24 tests de découverte et de parcours web avec une API Kubernetes simulée. Formatage vérifié. Ce total précède les évolutions du lanceur et de la caméra. |
| 14 décembre | [Préparation des pages 28 à 40](JOURNAL-DES-SEANCES.md#contrôles-hors-cluster-du-14-décembre) | 17 objets Kubernetes valides. Sur 57 ressources produites par Helm, 56 validées et une ignorée faute de schéma. Compteur de débit MediaMTX présent. Six tests simulés du module Kapsule réussis avec Terraform 1.17.1. |
| 15 décembre | Accès et mise à jour, rapports locaux 16 et 17 | Simulations Windows PowerShell réussies pour les accès, les refus et les échecs de création et de fin. Treize scénarios de mise à jour, dont le blocage du remplacement d’un relais. Contrôles statiques des règles Caddy. |
| 15 décembre | Caméra et postes, rapports locaux 14, 15 et 18 | Dernière compilation Debug des quatre projets réussie sans restauration. Syntaxe JavaScript vérifiée et présence de `camera.js` dans les ressources du site. L’audit NuGet actualisé et l’exécution des suites .NET et Node sur cette révision ne sont pas attestés. |

Les rapports locaux du 15 décembre sont des pièces de travail hors dépôt. Les [instructions de développement](REPRENDRE-LE-PROJET.md#3-développer-et-vérifier) permettent de refaire les contrôles à partir des sources.

## Vérifications à reprendre

Le tableau donne les critères d’acceptation au **15 décembre 2026**. Pour chaque essai, notez la date, la révision, le système, le réseau et le résultat. Masquez les identifiants, les liens privés et les accès.

| Parcours | Ce qu’il faut encore démontrer |
| --- | --- |
| Version courante | Restaurer les dépendances verrouillées, contrôler l’audit NuGet, compiler et exécuter les suites .NET, PostgreSQL et Node. Refaire le rendu Helm et les validations Kubernetes et Caddy après les changements du 15. |
| [Lanceur invité](INSTALLATION-PROF.md) | Essayer Windows et macOS depuis une copie neuve. Vérifier le code de 4 h, son remplacement, le refus après expiration et l’arrêt dans les 30 min de grâce. Contrôler que le jeton de publication disparaît du profil OBS à l’arrêt. |
| [Caméra et postes](WEB-ET-OBS.md#postes-connectés) | Vérifier l’apparition et la disparition des postes, les réservations et le comportement après déconnexion. Sur une partie réelle, comparer le clavier, la carte, le QR et le lecteur. Tester l’arrêt prioritaire et la lecture lorsque le jeu refuse la caméra. Contrôler les sauvegardes des réglages LoL. |
| [Création Kapsule et vidéo](GUIDE-SEANCE.md) | Obtenir les certificats des domaines avec tiret. Vérifier le code invité, la lecture et le son sur iPhone en réseau mobile, puis l’arrêt et le retour à l’accueil. Les publications OBS seules ne prouvent pas la lecture. |
| [Deux postes, page 24](DEPLOIEMENT-KUBERNETES.md#essai-à-deux-postes) | Obtenir deux QR distincts, vérifier la répartition sur deux relais prêts et arrêter un seul direct. Contrôler la capacité commune et le refus au plafond. |
| [Supervision, pages 28 à 32](DEPLOIEMENT-KUBERNETES.md#supervision-et-débit-des-relais) | Déployer `mon` et `adapt` dans `obs`. Vérifier les accès HTTPS de Grafana et Prometheus, leur authentification, les cibles de chaque relais, les six panneaux et l’absence de stockage persistant. |
| Débit et charge, pages 33 à 39 | Obtenir une valeur `lol_relay_bps` par relais, y compris au repos. Faire demander un deuxième relais au HPA vidéo, observer son attente et l’arrivée d’une deuxième machine sans perte du premier direct. |
| [Mise à jour en cours de lecture](DEPLOIEMENT-KUBERNETES.md#mettre-à-jour-pendant-une-séance) | Garder la même session, le même code et la lecture pendant une mise à jour du site. Vérifier le refus d’une modification de MediaMTX qui couperait le flux. |
| Fin de séance, page 40 | Exporter les preuves datées. Vérifier le second plan, le retrait de la supervision, la suppression complète et la fin des coûts récurrents. Tester aussi la récupération après une création partielle. |
| Lecteur et accessibilité | Installer l’application web progressive (PWA) en HTTPS. Vérifier le clavier, le focus, le lecteur d’écran, le zoom et les messages d’erreur. Aucune conformité RGAA ou Opquast n’est déclarée. |

Les **favoris** du schéma de cours n’ont pas d’implémentation dans le dépôt. Les commandes de caméra, elles, existent depuis le 15 décembre et dépendent des fonctions que le jeu expose en direct.
