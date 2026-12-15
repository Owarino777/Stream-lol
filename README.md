# LoL Watch Mobile

LoL Watch trouve la partie en cours d’un ami sur le serveur Europe de l’Ouest (EUW) de League of Legends.
Sur un ordinateur, l’agent lance le mode spectateur et pilote OBS Studio pour diffuser l’image et le son.
Sur téléphone ou ordinateur, ouvrez le lien ou scannez le QR code pour regarder le direct et, si le jeu le permet, piloter la caméra partagée.

## Schéma d’ensemble

```mermaid
flowchart LR
    A["Ordinateur de commande"] -->|Observer ou arrêter| B["Site et API"]
    B -->|Recherche de partie| R["Riot Games"]
    C["Poste de diffusion<br/>Lanceur, agent, LoL et OBS"] <-->|Missions et état| B
    C -->|Image et son| D["Relais vidéo MediaMTX"]
    D -->|Direct| E["Téléphone ou ordinateur"]
    E -->|Caméra| B
```

Le même PC peut héberger tout le projet en local. Sur Scaleway, le jeu et OBS restent sur le poste de diffusion.
Consultez [l’architecture et le lexique](docs/ARCHITECTURE.md) ou [l’état du projet et ses limites](docs/AVANCEMENT.md).

## Par où commencer ?

- **[Regarder une partie](docs/OBSERVER-UNE-PARTIE.md)** — Ouvrez le lien du direct dans un navigateur. Avec un code invité, lancez votre propre observation depuis la racine avec `lol-watch.cmd` sous Windows ou `lol-watch.command` sur Mac (`bash lol-watch.sh` dans le terminal).
- **[Tester en local](docs/TEST-LOCAL.md)** — Sur un PC Windows, lancez `installer\1-Installer.cmd`, puis `installer\2-Demarrer.cmd` et choisissez **2** pour essayer la vidéo et le son sans compte Riot.
- **[Déployer sur Scaleway](docs/DEPLOYER-SUR-SCALEWAY.md)** — Sous Windows, utilisez `cloud\demarrer.cmd` pour créer les ressources Kapsule, `cloud\mettre-a-jour.cmd` pour publier une mise à jour et `cloud\supprimer.cmd` pour retirer le déploiement.
- **[Développer](docs/REPRENDRE-LE-PROJET.md)** — Pour démarrer les composants séparément, utilisez `dev\web.cmd` et `dev\agent.cmd`. Sans option, ce dernier ouvre le [menu local](docs/WEB-ET-OBS.md#diagnostiquer-lol-et-utiliser-le-menu-local).

Les anciens raccourcis Windows à la racine redirigent vers les nouveaux chemins pendant une version.

## Limites à connaître

- Le poste qui exécute LoL doit être sous Windows ou macOS. Un navigateur suffit pour regarder.
- Depuis le patch 16.24, le joueur doit être en partie et dans la liste d’amis du compte connecté sur ce poste.
- La clé de développement Riot est valable 24 h. Seul l’organisateur en a besoin pour une partie réelle via le site.
- Les scripts d’installation locale et de déploiement sur Scaleway nécessitent Windows. L’expiration du code invité après 4 h ne supprime aucune ressource facturable.
- LoL Watch n’est pas approuvé par Riot Games et ne reflète pas les opinions de Riot Games. League of Legends et les propriétés associées appartiennent à Riot Games.
