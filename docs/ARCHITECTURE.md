# Architecture de LoL Watch

[Accueil](../README.md) · [Reprise du projet](REPRENDRE-LE-PROJET.md) · [État du projet](AVANCEMENT.md)

Le site décide **qui observe quelle partie et sur quel relais**. Le poste exécute le jeu et capture l’image. Le relais envoie le direct à chaque lecteur. Un seul PC peut cumuler ces rôles en local.

## Schéma sur Kapsule

Kapsule héberge les services dans un groupe de machines géré par Kubernetes. Caddy reçoit les requêtes HTTPS et les dirige vers le site ou vers le relais. Les flèches vidéo montrent le trajet des images et du son après la connexion.

```mermaid
flowchart TB
    Tel["Téléphone · lecteur"]
    Ordi["Ordinateur · administration ou lecteur"]
    Riot["API publiques Riot · Europe et EUW1"]
    subgraph Cloud["Scaleway"]
        Caddy["Caddy · accès HTTPS"]
        Web["Site et API LoL Watch"]
        DB[("PostgreSQL privé")]
        MTX["Relais vidéo MediaMTX"]
        Caddy -->|Pages et commandes| Web
        Caddy -->|Connexion vidéo| MTX
        MTX -->|Autorisation de publier ou de lire| Web
        Web <-->|Sessions et postes| DB
    end
    subgraph Poste["Poste de diffusion · Windows ou macOS"]
        Launcher["Lanceur"] --> Agent["Agent"]
        Agent -->|Lancement et arrêt| LCU["Client LoL · LCU"]
        LCU --> Jeu["LoL en mode spectateur"]
        Agent -->|Caméra| Locale["API locale du jeu · 2999"]
        Locale --> Jeu
        Jeu -->|Fenêtre et son| OBS["OBS Studio"]
        Agent -->|WebSocket local| OBS
    end
    Tel -->|Lecture et caméra| Caddy
    Ordi -->|Pages et commandes| Caddy
    Web -->|Recherche de partie| Riot
    Agent -->|Présence, demandes et résultats| Caddy
    OBS -->|Négociation WHIP| Caddy
    OBS ==>|WebRTC| MTX
    MTX ==>|WebRTC| Tel
    MTX ==>|WebRTC| Ordi
```

Une **API** est l’interface par laquelle deux programmes échangent des requêtes. **WebRTC** transporte le direct. **WHIP** négocie sa publication par OBS. **WHEP** négocie sa lecture par le navigateur. Le média passe directement par le port 8189 du relais en UDP ou TCP. Le site et PostgreSQL ne stockent aucune vidéo.

## Du Riot ID au direct

1. **Connecter le poste.** Le lanceur démarre l’agent. Celui-ci contacte le site depuis le poste, s’identifie et publie sa présence environ toutes les dix secondes. L’administration voit le poste, son occupation et la disponibilité de LoL, d’OBS et de la caméra.
2. **Demander une partie.** Saisissez le Riot ID complet dans le lanceur ou l’administration. Le lanceur réserve son poste. L’administration peut en choisir un ou laisser le premier agent libre prendre la plus ancienne demande sans attribution.
3. **Trouver la partie.** Le site [interroge Riot](../src/LoLWatch.Core/Infrastructure/RiotApiClient.cs) avec sa clé dans l’en-tête `X-Riot-Token`. Il obtient l’identifiant du joueur (PUUID) auprès du service Europe, puis la partie active et sa clé spectateur auprès du service EUW1.
4. **Créer la session.** Le site [choisit le relais prêt](../src/LoLWatch.Web/Relays/KubernetesRelayDirectory.cs) qui compte le moins de sessions actives. En cas d’égalité, il prend la première adresse par ordre alphabétique. La session garde ce relais et son propre chemin vidéo jusqu’à la fin. Une demande répétée avec le même identifiant et les mêmes paramètres retrouve sa session.
5. **Remettre la mission.** L’agent interroge le site. Celui-ci lui remet une seule fois les données de lancement et l’adresse WHIP, puis retire la clé spectateur du stockage des sessions. Une nouvelle instance de l’agent reçoit un autre identifiant. Elle ne reprend pas une mission déjà remise.
6. **Ouvrir LoL.** L’agent vérifie que le client est à l’accueil ou au salon. L’interface locale du client, appelée **LCU**, indique quels amis sont en partie. [L’agent](../src/LoLWatch.Agent/Infrastructure/LcuClient.cs) y lit une deuxième clé et l’identifiant de l’ami, puis les ajoute aux arguments de lancement. La recherche Riot peut donc réussir sans que l’observation démarre.
7. **Publier.** Une fois le mode spectateur détecté, l’agent pilote OBS par sa connexion locale WebSocket. OBS capture le jeu et publie vers MediaMTX. Le relais demande au site d’autoriser cette publication. L’état **Diffusion en cours** confirme qu’OBS envoie des données. Vérifiez la carte et le son dans le lecteur.
8. **Lire.** Le site génère le QR en SVG avec QRCoder. Sur Kapsule, le QR pointe vers le domaine vidéo. [Caddy](../k8s/caddy.yaml) y sert le lecteur LoL Watch. Le lecteur négocie le direct avec MediaMTX. Le lien de secours terminé par `/` ouvre le lecteur du relais.
9. **Arrêter.** Utilisez **S** dans le lanceur interactif ou **Arrêter** dans l’administration. Une demande encore en attente est annulée. Sinon, [l’agent titulaire](../src/LoLWatch.Agent/Infrastructure/AgentWorker.cs) arrête son flux OBS puis son spectateur et rapporte le résultat. Fermer le lecteur ne coupe pas la diffusion.

Une observation occupe un poste. Par défaut, le site admet six sessions actives, réglables de 1 à 50 par `MAX_ACTIVE_SESSIONS`. L’attente, le démarrage, la diffusion et l’arrêt en cours comptent dans ce plafond. Après 30 secondes sans signal, un poste disparaît de la liste. Une réservation ciblée reste attachée à ce poste. Annulez-la avant de choisir son remplaçant.

## Du bouton caméra au jeu

**Toute personne qui possède le lien peut agir sur le même cadrage.** Le lecteur ne donne aucun droit d’arrêt de la diffusion.

1. Un spectateur choisit un champion dans le lecteur, sur la page du QR ou sur la carte d’administration. [Le module caméra](../src/LoLWatch.Web/wwwroot/camera.js) envoie la commande à `/api/public/sessions/{id}/camera`.
2. [Le site](../src/LoLWatch.Web/Sessions/SessionCamera.cs) vérifie que la session diffuse. Il accepte au plus quatre commandes par seconde et par session. Les trois plus récentes restent en attente au maximum dix secondes. Une réponse HTTP 202 confirme la mise en file.
3. Quand la caméra est disponible, seul l’agent titulaire peut retirer la plus ancienne commande encore valable. Il interroge la file au plus une fois par seconde. Les touches du lanceur rejoignent le traitement local. Une seule commande s’exécute à la fois et l’arrêt reste prioritaire.
4. [Le client caméra](../src/LoLWatch.Agent/Infrastructure/GameCameraClient.cs) consulte l’API du **jeu** sur le poste, en HTTPS sur le port 2999. Il utilise `/replay/render` pour le cadrage et `/replay/playback` pour la lecture. Il cherche les champions dans `/liveclientdata/playerlist`. Le jeu peut refuser une commande pendant un direct.
5. L’agent renvoie au site la disponibilité, le résultat et les noms de champions connus. Les lecteurs voient le même résultat et le changement dans la vidéo. À l’arrêt ou en cas d’échec, le site efface la file et le résultat.

Le lanceur peut activer `EnableReplayApi` dans la configuration de LoL. Consultez [les sauvegardes, la restauration et les touches](OBSERVER-UNE-PARTIE.md#piloter-la-caméra). L’observation peut continuer sans commande caméra.

## Ce qui change selon l’hébergement

| Configuration | Sessions et présence | Accès au direct |
| --- | --- | --- |
| [PC local](TEST-LOCAL.md) | Une instance du site, fichiers JSON dans un volume local | Le QR ouvre le site sur le réseau privé. En HTTP, le lecteur intègre celui de MediaMTX. |
| [Machine virtuelle](DEPLOIEMENT-SCALEWAY.md) | Même stockage JSON | Caddy sert le site et un relais fixe en HTTPS. |
| [Kapsule](DEPLOIEMENT-KUBERNETES.md) | Plusieurs instances du site peuvent partager PostgreSQL | Un Caddy par machine, au plus un relais par machine. L’API découvre les relais prêts. |
| [Serverless](DEPLOIEMENT-SERVERLESS.md) | Une instance web avec un disque éphémère | Le module ne fournit aucun relais vidéo. |

Sans `DATABASE_URL`, [le stockage fichier](../src/LoLWatch.Web/Sessions/FileSessionBackend.cs) garde les clés spectateur en mémoire. Un redémarrage du site marque les sessions actives en échec. Avec cette variable, [PostgreSQL](../src/LoLWatch.Web/Sessions/PostgresSessionBackend.cs) conserve les sessions entre instances. Une transaction et un verrou commun évitent de remettre deux fois une mission. Les règles métier restent dans [SessionStore](../src/LoLWatch.Web/Sessions/SessionStore.cs).

## Lexique

| Terme | Sens dans ce projet |
| --- | --- |
| Poste | Ordinateur qui exécute LoL, OBS et l’agent. Son libellé court identifie le lancement en cours. |
| Lanceur | Programme que vous ouvrez pour préparer le poste, saisir le code et demander une observation. |
| Agent | Programme local qui reçoit les missions et pilote LoL, la caméra et OBS. Le lanceur interactif et l’agent tournent dans le même processus .NET. |
| Session | Une observation ou un test, avec son identifiant, son état, son poste éventuel, son relais et son QR. |
| Mission | Ordre de démarrage ou d’arrêt que le site remet à un agent. Les commandes caméra ont leur propre file. |
| Relais | Serveur MediaMTX qui reçoit le flux OBS et le distribue aux lecteurs. |
| Code invité | Accès confidentiel du lanceur au site déployé. Il contient l’adresse du site, une clé d’agent temporaire, le jeton de publication et une échéance. Son encodage est réversible. |
| Jeton admin | Clé `ADMIN_TOKEN` qui ouvre l’administration du site. Réservez-la à l’organisateur. |
| Jeton de publication | Clé `MEDIAMTX_PUBLISH_TOKEN` utilisée par OBS pour publier. Elle reste commune aux postes du même déploiement, même après renouvellement du code invité. |
| Déploiement | Ensemble des ressources qui hébergent le site et ses services. Un déploiement peut servir plusieurs sessions. L’expiration du code ne supprime aucune ressource. |

Consultez [les contrats HTTP et les réglages OBS](WEB-ET-OBS.md) pour intervenir sur un composant.
