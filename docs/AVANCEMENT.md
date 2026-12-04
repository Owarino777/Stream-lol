# État du projet et critères de validation

Dernière mise à jour : 4 décembre 2026. Ce suivi distingue un comportement confirmé sur le poste ou le téléphone, une implémentation testée avec dépendances simulées et une étape encore à réaliser. Il ne constitue pas une déclaration de conformité RGAA ou Opquast.

## Résultat actuel

Le service fonctionne en réseau local : recherche d'un joueur EUW depuis le web, lancement de LoL par l'agent Windows, capture OBS, publication WHIP, relais MediaMTX et lecture d'une vraie partie sur téléphone via QR code. L'arrêt du spectateur depuis le menu local a été corrigé puis confirmé par l'utilisateur. Le chargement des données Riot reste parfois intermittent ; son [diagnostic documenté](DEPANNAGE.md#chargement-spectateur-intermittent) ne conclut pas à une cause certaine.

## Premier support : infra.pdf

| Pages | Exigence | État | Preuve ou limite |
| --- | --- | --- | --- |
| 4 | OBS → conteneur MediaMTX, WHIP et lecteur WebRTC sur mobile | Validé en local | L'utilisateur a confirmé vidéo et son sur son téléphone. |
| 5–6 | Recherche Riot ID → PUUID → partie active EUW | Validé | Recherche réelle puis ouverture de la partie. Les clés restent masquées. |
| 6 | Lancer l'observation depuis l'agent | Validé avec réserve de fiabilité | Partie réellement affichée ; certains premiers chargements échouent avant une nouvelle tentative explicite. |
| 6 | Quitter l'observation sur demande | Validé depuis le menu local | Option 3 confirmée par l'utilisateur le 6 novembre ; fermeture ciblée Windows et retour LCU vérifiés. |
| 7 | Recherche déportée au web et missions transmises à l'agent | Validé | Session réelle lancée depuis le web, état Watch reconnu et flux lu. |
| 7 | Capture du jeu, résolution, fréquence et débit fixes | Validé sur le poste testé | Capture de jeu et son observés ; profil OBS réglé sur 1280 × 720, 30 images/s, 4000 kbit/s. |
| 8 | Identifiant unique, relais conservé, liens dynamiques et QR | Validé en local | Une vraie partie a été lue sur téléphone après scan. |
| 7–8 | Arrêt web de bout en bout après le nouveau correctif Watch | À revérifier | Mode sans Riot déjà validé ; refaire le bouton Arrêter avec une vraie partie et le nouvel agent. |
| 9–10 | Présentation Terraform et exemple Nginx | Explication consultée | Exemple pédagogique non exécuté ensemble. Ne pas le présenter comme réalisé. |
| 11 | VM cloud, réseau, démarrage Compose et vidéo depuis le téléphone | Fait le 4 décembre 2026 : QR lu sur téléphone, second plan No changes, VM supprimée | Le 1er décembre : registre et namespace créés, image poussée, plan réel du conteneur (1 to add) puis destruction. Conteneur web jamais déployé, vidéo cloud non testée. Le module VM, seul à transporter la vidéo, est la procédure retenue : voir [VM](DEPLOIEMENT-SCALEWAY.md). |

Le premier PDF n'est donc pas entièrement terminé : il manque un déploiement cloud effectif et la lecture vidéo depuis le cloud. Le cycle d'arrêt web reste un dernier contrôle local après la correction du menu.

## Audit du schéma d'architecture et des diapositives

Comparaison effectuée le 6 novembre 2026 avec les captures fournies et les 18 pages du deuxième PDF. Les pages indiquées dans ce suivi sont les pages physiques du PDF : après la page 11, certains numéros inscrits en bas des diapositives sont décalés d'une unité.

Les exercices locaux des pages 4–8 sont couverts par les trois applications actuelles, avec les limites explicites ci-dessus. Le lecteur est une application web mobile avec fichiers de PWA, conformément au format retenu avec l'utilisateur ; aucune application native Android/iOS n'a été créée. Il intègre la page MediaMTX, dont le lecteur effectue les échanges WHEP ; le JavaScript de notre application ne négocie pas lui-même WHEP. Le QR ouvre bien la page de lecture du relais, et non l'URL technique `/whep`.

Le grand schéma représente une cible plus large que ce MVP. Il n'est pas entièrement réalisé :

| Élément du schéma | Situation réelle |
| --- | --- |
| API/backoffice : recherche et sessions | Présents dans LoLWatch.Web. |
| Utilitaire Windows : missions, lancement et capture OBS | Présents dans LoLWatch.Agent ; un seul poste simultané. |
| Disponibilité des postes et affectation à un parc de PC | Pas de registre de postes ni de heartbeat dédié ; l'agent interroge le serveur pour ses missions. |
| Favoris du joueur | Non implémentés. |
| Commandes caméra depuis le mobile | Non implémentées ; caméra réglée dans le jeu. |
| Cluster Kubernetes et pods | Non implémentés ; préparation d'une VM Linux avec Compose. |
| HPA CPU et réseau, ajout de workers et de relais | Non implémentés ; aucun autoscaling réel. |
| Prometheus, Grafana et adaptateur de métriques | Non implémentés ; les métriques MediaMTX sont désactivées dans la configuration actuelle. |
| PostgreSQL managé | Non implémenté ; sessions JSON pour une seule instance web. |
| Plusieurs relais et répartition des observations | Non implémentés ; une base URL MediaMTX configurée. |

La mention « service autoscalable » n'est donc pas un résultat atteint. Les pages 11–18 du support détaillent d'abord une étape à une VM. Cette étape peut être réalisée sans ajouter maintenant tous les composants du schéma ; ils restent à développer si une séance ou un livrable ultérieur les exige.

Contrôles refaits pendant cet audit : 118 tests .NET réussis en Debug, vérification du formatage, configuration Terraform valide et initialement 4 tests de plan simulé réussis. La préparation complémentaire ci-dessous porte ce dernier total à 6 et valide aussi le rendu YAML de cloud-init. Aucun appel de création Scaleway n'a été exécuté. L'archive cloud a été régénérée avec exclusion des dossiers data et des fichiers .env locaux ; la présence d'un fichier de sessions dans le dossier source ne doit pas l'embarquer dans le déploiement.

## Variante Serverless essayée le 1er décembre 2026 (secondaire)

L'enseignant a accepté Container Registry + Serverless Containers pour le web, à condition de produire un plan Terraform et de détruire les ressources en fin de séance. Ce qui a été réalisé, d'après le journal de séance :

| Étape | Résultat |
| --- | --- |
| Namespace Serverless et registre `lol-watch-roman-malik` (fr-par) | Créés dans la console. |
| Image `lol-watch-web:tp-serverless` | Poussée (digest `sha256:936e6f37cc0b…30dad5`). |
| Plan Terraform réel du conteneur | `1 to add, 0 to change, 0 to destroy`, non appliqué. |
| Conteneur web | Jamais déployé. |
| Destruction | Namespaces importés puis `Destroy complete! Resources: 2 destroyed.` à 16 h 36 ; state vide. |

Le module versionné [infra/scaleway-serverless](../infra/scaleway-serverless) remplace les scripts temporaires de cette séance : un seul state, deux phases (registre + namespace, puis conteneur après le push). **Question ouverte auprès de l'enseignant : où héberger MediaMTX** (port 8189 UDP/TCP, authentification vers le web) pour valider la lecture en 4G/5G ? Autre point à confirmer : endpoint `public` protégé par les jetons de l'application, l'option `private` exigeant un jeton IAM que l'agent n'envoie pas. Procédure : [DEPLOIEMENT-SERVERLESS.md](DEPLOIEMENT-SERVERLESS.md).

**Décision du 4 décembre 2026 : retour à la VM DEV1-M du PDF.** Serverless ne peut pas exposer le port média 8189, alors que la page 11 exige le QR vidéo lu sur téléphone. Le module VM ne fait transiter aucun secret applicatif par Terraform : les clés Scaleway passent par l'entrée standard du conteneur Terraform, les secrets de l'application par SSH vers la VM uniquement.

## Deuxième support : Infra 2 - Scaleway.pdf

Les pages 1–11 reprennent le premier parcours. Les pages 12–18 précisent le déploiement final et la remise en état du compte cloud. L'utilisateur a indiqué avoir reçu une invitation à une organisation ou un projet de l'école ; l'accès effectif, les permissions et les identifiants d'équipe restent à vérifier.

| Pages | Travail demandé | État du dépôt ou action restante |
| --- | --- | --- |
| 12 | Outils, équipe, accès API, IDs de projet/organisation et clé SSH | Terraform présent localement ; préparer les accès dans l'organisation fournie, sans partager les secrets. Vérifier la zone de l'équipe. |
| 13 | Clé IAM SSH, IP publique, groupe de sécurité et VM DEV1-M | Les quatre ressources sont décrites, DEV1-M verrouillé ; projet et zone explicites, noms et tags d'équipe. Valeurs réelles et permissions à confirmer avant création. |
| 13 | Disque SBS de 20 Go, 5 000 IOPS, suppression avec la VM | Remplacé par un disque local `l_ssd` 40 Go (droit Block Storage absent, validé par l'enseignant le 4 décembre) ; suppression avec la VM. |
| 13 | cloud-init.yaml pour Docker et Compose v2 | Fichier séparé présent et rendu YAML vérifié. Provider dans providers.tf, contraintes de version dans versions.tf. Exécution du démarrage à tester sur la VM. |
| 14 | Outputs public_ip, web_url, mediamtx_base_url, plan relu et apply | Les trois outputs sont présents, avec les anciens noms conservés. Le vrai plan et sa relecture restent à faire. Aucun apply réel effectué. |
| 15–16 | Déployer le web et MediaMTX, annoncer l'IP publique, relier l'agent et le QR | Dockerfile, Compose et configuration existent. Déploiement et connexions externes à tester. |
| 17 | Lecture en réseau mobile, preuves et second plan No changes | À réaliser après le déploiement ; un test local et un plan simulé ne suffisent pas. |
| 18 | Suppression des ressources de l'équipe et state vide | À réaliser après démonstration et relecture du plan de suppression. Aucun ordre de destruction n'a été exécuté à partir de ce document. |

L'organisation, la zone et l'identifiant d'équipe sont des entrées obligatoires, sans choix partagé par défaut ; la clé est fournie par son chemin .pub. Le message de l'enseignant confirme le compte partagé, DEV1-M uniquement et la suppression en fin de séance. Le projet de l'équipe n'est pas encore identifié dans la liste de l'organisation ; aucune ressource ne sera créée sur la seule base des captures.

Différences de la variante retenue : destination `/opt/lol-watch` au lieu de `/opt/lol` dans l'exemple ; Caddy/HTTPS sur 80/443 et du média TCP en complément de l'UDP, alors que le cours illustre du HTTP public sur 80/8889. Le web et MediaMTX restent accessibles par le proxy HTTPS. L'agent refuse volontairement les destinations HTTP publiques : ne pas recopier ces URLs dans cette configuration. Ces choix et leurs limites sont décrits dans [le guide Scaleway](DEPLOIEMENT-SCALEWAY.md).

## Vérifications transverses

| Contrôle | Résultat connu | Limite |
| --- | --- | --- |
| Tests .NET | 118 tests réussis le 4 décembre 2026 dans le SDK .NET 10 Linux (Docker) ; formatage vérifié | Tests métier/clients/API principalement simulés ; ne prouvent pas la disponibilité des services Riot. |
| Formatage et erreurs d'espacement | Contrôles exécutés après le correctif | À relancer pour une future modification de code. |
| Arrêt Windows réel | Spectateur fermé, état Watch None, client LoL conservé ; option 3 confirmée | Rejouer l'arrêt depuis le web avec la nouvelle version. |
| Lecteur mobile | Test physique avec QR, vidéo et son | Installation de la PWA en HTTPS non testée. |
| Interface | Vérifications Chrome au format mobile et interactions effectuées | Audit complet clavier, lecteur d'écran, zoom et autres navigateurs non effectué. |
| Secrets | Saisie masquée, réponses sensibles non journalisées, exclusions Git | Les journaux créés par Riot peuvent contenir les arguments ; ne pas les partager bruts. |
| Terraform | Module VM : 6 tests simulés réussis le 4 décembre (le formatage d'un fichier de test, annoncé vérifié le 6 novembre, a été corrigé). Module Serverless : validation avec le schéma du provider et 8 tests simulés réussis | Aucun apply réel ; vérifier projet, zone, droits, disponibilité, coût et dérive réelle. |
| Smart App Control (Windows) | Activé sur le poste : bloque le provider Terraform, la DLL de tests et l'exécutable hôte .NET. Contournements : `UseAppHost=false` pour l'agent et le web, Terraform (`scripts/terraform-scaleway.ps1`) et tests dans Docker | Le désactiver est irréversible sans réinstaller Windows. |
| Git | Snapshot initial du 3 novembre en 12 commits ; mise à jour du 6 novembre en trois premiers groupes puis deux groupes pour l'alignement technique du TP et sa documentation | Au maximum 10 fichiers par commit. `git status -sb` permet de vérifier la synchronisation avec origin/main ; aucun déploiement cloud n'est déclenché par ce versionnement. |

## Prochaines actions

1. Rejouer en local une session web réelle jusqu'au bouton Arrêter (OBS arrêté, jeton de publication effacé du profil OBS, spectateur fermé, session Terminée).
2. Vérifier la clé API Scaleway (validité, expiration) et préparer `infra/scaleway/terraform.tfvars` (identifiants seulement).
3. En séance, suivre [la procédure VM](DEPLOIEMENT-SCALEWAY.md) : plan relu (4 to add) et capture, apply, secrets par `configure-cloud.ps1`, test QR en 4G/5G, second plan **No changes**.
4. Détruire avant de quitter la séance : plan de suppression relu (4 to destroy), `state list` vide, console vérifiée.

Kubernetes, autoscaling, base managée et supervision distribuée appartiennent à l'architecture cible ; ils ne sont pas implémentés dans ce MVP à une VM et ne sont pas à présenter comme achevés.

## Documents et historique

- [README et commandes principales](../README.md).
- [Changelog rétrospectif et jalons Git](../CHANGELOG.md).
- [Déploiement VM (principal)](DEPLOIEMENT-SCALEWAY.md).
- [Déploiement Serverless (secondaire)](DEPLOIEMENT-SERVERLESS.md).
- [Commande web et OBS](WEB-ET-OBS.md).
- [Test sans Riot](TEST-DIFFUSION.md).
- [Dépannage et cas intermittents](DEPANNAGE.md).
