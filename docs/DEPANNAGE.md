# Incidents connus et diagnostic

État au 14 décembre 2026. Ce guide conserve les constats utiles aux essais réels. Les causes non démontrées sont signalées comme hypothèses. Ne pas joindre de clé Riot, de clé spectateur, de PUUID, de mot de passe OBS ou de lockfile à un signalement.

## Observation depuis le patch 16.24 : amis seulement

Le 14 décembre, le jeu lancé avec les trois arguments habituels s'est arrêté au démarrage de `GridSpectator`. Le journal signale deux arguments manquants.

```text
ReplaySpectatorDataSource: grid spectating requires -SpectatorKey and -TargetPuuid (key missing, puuid missing).
Replay grid connection failed
```

La clé `observers.encryptionKey` de Riot reste dans le premier argument. Réutilisée pour `-SpectatorKey`, elle a laissé le téléchargement bloqué à « Fetch MetaData Phase ».

Depuis le menu local comme depuis le web, l'agent cherche le Riot ID dans `GET /lol-chat/v1/friends` du client LoL. Il ajoute au lancement la clé `lol.spectatorKey` de l'ami et son `puuid` local pour `-TargetPuuid`. Validé le 14 décembre à 16 h 29 : l'agent a lu la clé dans la présence d'un ami en partie (file 2400), lancé le jeu avec `-SpectatorKey` et `-TargetPuuid`, et la carte s'est affichée 8 s plus tard (« Replay connection ready »).

**Il faut un ami en partie observable.** Ajoute le joueur au compte connecté sur le poste de l'agent et attends qu'il soit en partie. Si l'ami est introuvable ou si les données nécessaires manquent, l'agent explique le problème sans lancer le jeu.

## Chargement spectateur intermittent

### Symptôme et faits observés

Une recherche de joueur aboutit et la LCU ouvre le jeu. L'écran des champions apparaît, mais la carte ne se charge pas ; LoL affiche « Chargement des données spectateur impossible. Le jeu va s'arrêter. ».

Le 6 novembre, les deux journaux successifs `2026-11-06T15-16-18` et `2026-11-06T15-18-26` ont été comparés localement :

| Vérification | Première tentative | Deuxième tentative |
| --- | --- | --- |
| Partie, serveur et clé spectateur | Identiques entre les deux lancements | Identiques entre les deux lancements |
| Informations initiales de la partie | Reçues | Reçues |
| Résultat du téléchargement | Erreur de récupération des blocs vers 110 secondes, puis sortie | Partie réellement démarrée vers 55 secondes |
| Pseudo recherché | Premier joueur de cette partie | Autre joueur de cette même partie |

La clé a uniquement été comparée en mémoire ; sa valeur et son empreinte ne sont pas conservées dans ce document. Le changement de joueur n'a pas changé les paramètres de connexion à la partie lors de cet essai.

### Interprétation et limites

La recherche API d'une partie active, l'acceptation du lancement par la LCU et la disponibilité des blocs de données du jeu sont des étapes différentes. L'échec a été observé dans le téléchargement effectué par LoL, avant la capture OBS et le transport MediaMTX.

Une préparation différée des données, un délai du système spectateur ou un échec transitoire du client/serveur constituent des hypothèses compatibles avec cette succession. Les journaux ne démontrent pas lequel est responsable. Ils ne permettent pas non plus de garantir qu'un deuxième essai réussira toujours. Les [notes historiques Riot du patch 14.1](https://www.leagueoflegends.com/en-us/news/game-updates/patch-14-1-notes/) décrivent une attente du système spectateur ; elles ne prouvent pas la cause de cet incident ni un délai exact du client actuel.

### Conduite à tenir

1. Fermer le message d'erreur et vérifier qu'il ne reste aucune fenêtre de jeu bloquée.
2. Vérifier le retour à l'accueil du client LoL. Le menu local permet un diagnostic avec le choix 4.
3. Relancer une recherche avec le même Riot ID si le joueur est toujours en partie. Changer de pseudo n'est pas une solution requise.
4. Dans le parcours web, arrêter ou nettoyer explicitement la session en échec avant d'en créer une autre, en gardant le même agent ouvert. Si l'état de l'agent est incertain, quitter l'observation manuellement avant de le redémarrer.
5. En cas de nouvel échec, arrêter les tentatives répétées et relever l'heure, le message exact et les étapes atteintes. Si possible, comparer avec une observation lancée directement depuis le client LoL.

L'agent ne relance pas automatiquement le jeu après cet échec. Ajouter un délai ou un retry arbitraire risquerait de masquer un autre problème ou de lancer une observation en double. Le statut web Diffusion en cours confirme l'envoi de vidéo par OBS, pas à lui seul l'affichage de la carte : la validation visuelle reste nécessaire.

Les journaux sont dans `<installation LoL>/Logs/GameLogs`. Certains en-têtes contiennent les arguments de lancement et donc des secrets. Ne pas partager le fichier brut ; extraire seulement les événements utiles après masquage.

## Arrêt Watch et métadonnées Windows masquées

Sur le client testé, une observation lancée par `/lol-gameflow/v1/watch/launch` donne `WatchInProgress`, alors que le gameflow principal reste à `None` et que `/spectate` vaut false. La route `/spectate/quit` ne permettait pas d'arrêter cette lecture Watch.

Une première fermeture ciblée a refusé l'arrêt : « Impossible d'identifier un unique processus spectateur lancé par cet agent ». Windows masquait le chemin et la ligne de commande dans CIM, malgré la présence du processus.

Le correctif utilise le chemin lu avec les droits Windows minimaux, le parent LCU, la date de création et les arguments attendus. Quand la ligne de commande est masquée, il recoupe un unique journal de lancement récent. Il ferme seulement le processus appartenant à cette observation, revalide l'identité avant une terminaison éventuelle et attend le retour LCU. Voir [les protections et le test de l'arrêt](WEB-ET-OBS.md).

Validation réelle le 6 novembre : processus spectateur fermé, client LoL conservé et état Watch revenu à None. L'utilisateur a confirmé ensuite l'option 3 dans une nouvelle observation lancée par le même agent. Le cycle web complet après ce correctif reste à rejouer.

Si le refus persiste, garder le message exact et quitter depuis le jeu. Ne pas désactiver les protections Windows, ne pas tuer tous les processus portant le nom du jeu et ne pas redémarrer l'agent pour lui faire reprendre une observation dont il a perdu la propriété.

## Autres incidents rencontrés

| Symptôme | Vérification ou action |
| --- | --- |
| Clé Riot refusée alors que le portail indique encore une validité | Copier la clé actuelle et utiliser le choix 5 pour remplacer celle gardée en mémoire. Un refus 401/403 ne prouve pas à lui seul une expiration. |
| Serveur indisponible dans l'agent | Garder le serveur web et l'agent dans deux terminaux simultanément. `/api/agent/claim` avec HTTP 204 indique une attente normale de mission. |
| Mot de passe WebSocket OBS refusé | Utiliser le mot de passe d'OBS → Outils → Paramètres du serveur WebSocket, puis vérifier `agent.cmd --obs-diagnostic`. Ce mot de passe est distinct des trois clés d'accès web. |
| Aucune partie active accessible | Vérifier Riot ID complet, plateforme EUW et partie toujours en cours. Une réponse 404 ne distingue pas toutes les causes d'indisponibilité. |
| Observation n'appartenant pas à l'agent | Le processus ou la session n'est pas détenu par cette instance, notamment après redémarrage. Vérifier et quitter manuellement avant une nouvelle session. |
| Aucune vidéo sur `/test` | Utiliser le lien ou le QR de la session en diffusion. Chaque nouvelle session a son propre chemin ; le démarrage manuel d'OBS peut conserver une ancienne destination. |
| Vidéo inaccessible après Arrêter | Une session terminée ne conserve pas d'enregistrement. Créer une nouvelle session. Fermer seulement le lecteur permet de rouvrir le même lien tant que la diffusion continue. |
| Gel ou noir lorsque Chrome est recouvert ou réduit | Limite observée avec la fenêtre de test capturée. Garder une fenêtre dédiée visible et non réduite ; ne pas en déduire que le transport WebRTC est en panne. |
| Capture du jeu noire en revenant à OBS | Sur le poste testé, le mode Sans bordure a permis la capture. Vérifier la vraie fenêtre `League of Legends.exe`, puis réinitialiser et ajuster sa transformation. Ne pas garantir le rendu d'un jeu réduit. |
| Téléphone sur un autre réseau ou IP du PC changée | Vérifier l'adresse du relais, les ports publiés et l'annonce WebRTC. L'IP doit correspondre au réseau actuel ; localhost sur téléphone désigne le téléphone. |
| Accès spectateur bloqué au campus | Une requête de diagnostic a été redirigée vers une page Meraki « Website blocked », catégorie Games. Ce constat concernait ce réseau ; il ne démontre pas la cause des essais faits ailleurs. |

## Informations utiles pour un prochain diagnostic

Conserver la date et l'heure, les versions du client et d'OBS, le mode local ou web, le réseau utilisé, le message exact et les étapes atteintes : recherche, ouverture du jeu, carte visible, aperçu OBS, lecture sur téléphone, arrêt. Indiquer également si l'agent a été redémarré. Les identifiants d'accès et les journaux non filtrés ne doivent pas être ajoutés au dépôt.
