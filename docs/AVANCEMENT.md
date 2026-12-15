# État du projet

[Retour au README](../README.md) · [Guide de reprise](REPRENDRE-LE-PROJET.md) · [Historique des changements](../CHANGELOG.md)

**Pour vérifier rapidement la diffusion, commencez sur [un PC Windows](TEST-LOCAL.md).** Le mode test envoie une horloge et une tonalité au téléphone sans dépendre de Riot. Passez ensuite à une vraie partie pour vérifier le spectateur et la capture du jeu.

## Ce qui a fonctionné en conditions réelles

| Parcours | Résultat observé | Limite de la vérification |
| --- | --- | --- |
| [Diffusion locale](TEST-DIFFUSION.md) | La lecture par QR, l’image, le son et l’arrêt ont fonctionné sur téléphone. L’installation Windows a aussi couvert la préparation des services, le chiffrement des jetons et la désinstallation. | Le test avec l’horloge ne lance ni LoL ni la caméra du jeu. |
| [Observation d’un ami](OBSERVER-UNE-PARTIE.md) | Avec le patch 16.24, le client Windows a fourni les informations de l’ami en partie. L’agent a lancé le spectateur, OBS a publié le flux et un téléphone l’a lu sur le même Wi-Fi. | L’essai local ne vérifie pas le réseau mobile, macOS ni le fonctionnement du lanceur sur un poste neuf. |
| [Machine virtuelle](DEPLOIEMENT-SCALEWAY.md) | Le site HTTPS a répondu, le QR a permis la lecture en réseau mobile et le bouton **Arrêter** a fonctionné. | Cette variante utilise un relais fixe et conserve les sessions dans un fichier. |
| [Kapsule](DEPLOIEMENT-KUBERNETES.md) | Une configuration à relais fixe a permis la lecture sur téléphone. Après remplacement du pod API, l’agent a pu arrêter la même session conservée dans PostgreSQL. | Avec la découverte automatique des relais, des flux OBS ont atteint MediaMTX. La lecture sur téléphone avec cette configuration reste à confirmer. |
| [Ajustement de l’API](DEPLOIEMENT-KUBERNETES.md#essai-facultatif-de-charge-de-lapi) | Le contrôleur horizontal de pods (HPA) a atteint six instances puis est revenu à une. | Le démarrage de .NET avait déjà déclenché la hausse avant la charge k6. Le débit vidéo dépend d’un autre contrôleur. |
| [Serverless](DEPLOIEMENT-SERVERLESS.md) | Le site et l’agent ont pu lancer le spectateur et transmettre l’arrêt. | Le module déploie le site seul. La lecture à distance exige un relais vidéo externe. |

Ces résultats concernent les configurations essayées. **La version actuelle de Kapsule reste à vérifier de bout en bout.** Un refus de certificat HTTPS a interrompu un démarrage. La sauvegarde des certificats et le changement de domaine ont été testés localement.

## Ce qui reste à vérifier

| Fonctionnalité | Vérification à réaliser |
| --- | --- |
| [Déploiement et HTTPS](DEPLOYER-SUR-SCALEWAY.md) | Obtenir les certificats des domaines avec tiret, remplacer un pod Caddy et vérifier la restauration. Contrôler le QR, l’image et le son sur téléphone en réseau mobile, puis l’arrêt. |
| [Accès invité](OBSERVER-UNE-PARTIE.md#démarrer-et-arrêter-une-observation) | Sur Windows et macOS, vérifier le code de 4 h, son remplacement, l’expiration et les 30 min supplémentaires pour demander l’arrêt. Contrôler l’effacement du jeton de publication dans OBS. |
| [Postes et caméra partagée](WEB-ET-OBS.md#postes-connectés) | Vérifier les réservations et les déconnexions. Comparer les commandes du clavier, du lecteur, du QR et de l’administration. Tester la priorité de l’arrêt et la lecture quand le jeu refuse la caméra. |
| [Deux postes de diffusion](DEPLOIEMENT-KUBERNETES.md#essai-à-deux-postes) | Obtenir deux QR distincts, vérifier la répartition sur deux relais prêts et arrêter un seul direct. Vérifier le refus au plafond de sessions. |
| [Supervision et débit](DEPLOIEMENT-KUBERNETES.md#supervision-et-débit-des-relais) | Vérifier l’authentification HTTPS de Grafana et Prometheus, les six panneaux et la collecte de chaque relais. Contrôler que Prometheus Adapter expose `lol_relay_bps` par pod, y compris au repos. |
| [Capacité vidéo](DEPLOIEMENT-KUBERNETES.md#provoquer-la-demande-dun-deuxième-relais) | Observer la demande d’un deuxième relais par le HPA, l’ajout d’une machine au groupe de workers et la continuité du premier direct. |
| [Mise à jour](DEPLOIEMENT-KUBERNETES.md#mettre-à-jour-le-déploiement) | En pleine lecture, vérifier la conservation de la session et des accès, puis le blocage d’un remplacement de MediaMTX qui couperait le flux. Ces scénarios ont été simulés hors ligne. |
| [Suppression](DEPLOYER-SUR-SCALEWAY.md#supprimer-le-déploiement) | Vérifier la reprise après une création partielle, le retrait de la supervision, l’inventaire des ressources restantes et la [fin des coûts récurrents](REPRENDRE-LE-PROJET.md#contrôler-la-facturation). Un état Terraform vide ne suffit pas à confirmer la facture. |
| [Version courante](REPRENDRE-LE-PROJET.md#3-développer-et-vérifier) | Rejouer les suites .NET, PostgreSQL et Node, contrôler les dépendances, les manifestes, Helm et Caddy. Tester l’installation du lecteur en HTTPS, le clavier, le focus, le lecteur d’écran et le zoom. |

## Limites connues

- Le joueur doit être un ami du compte LoL connecté au poste de diffusion et être en partie sur EUW. Le [chargement du spectateur](DEPANNAGE.md#chargement-spectateur-intermittent) échoue parfois avant la capture OBS. La cause reste indéterminée.
- Chaque poste exécute une seule observation à la fois. Le site accepte six sessions actives par défaut. Ajouter un relais ne crée pas de poste de diffusion.
- Toute personne ayant le lien de lecture peut agir sur le même cadrage si le jeu le permet. Fermer le lecteur laisse la diffusion active.
- Le HPA vidéo vise 4 Mbit/s de débit sortant moyen par relais, avec au plus trois relais et un seul par machine. La réduction automatique du nombre de relais est désactivée pour protéger les directs. [Surveillez les ressources](DEPLOIEMENT-KUBERNETES.md#supervision-et-débit-des-relais) même quand le trafic baisse.
