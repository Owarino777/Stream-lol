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
Consultez [l’architecture et le lexique](docs/ARCHITECTURE.md) ou [les validations et leurs limites](docs/AVANCEMENT.md).

## Par où commencer ?

- **[Regarder une partie](docs/INSTALLATION-PROF.md)** — Ouvrez un direct ou utilisez le code invité pour lancer votre propre observation.
- **[Organiser une séance](docs/GUIDE-SEANCE.md)** — Préparez votre première installation, démarrez Kapsule et supprimez les ressources après usage.
- **[Développer](docs/REPRENDRE-LE-PROJET.md)** — Repartez d’un dépôt neuf, essayez le projet en local, puis compilez et testez.

## Limites à connaître

- Le poste qui exécute LoL doit être sous Windows ou macOS. Un navigateur suffit pour regarder.
- Depuis le patch 16.24, le joueur doit être en partie et dans la liste d’amis du compte connecté sur ce poste.
- La clé de développement Riot est valable 24 h. Seul l’organisateur en a besoin pour une partie réelle via le site.
- Les scripts d’installation locale et de gestion de séance nécessitent Windows.
- LoL Watch n’est pas approuvé par Riot Games et ne reflète pas les opinions de Riot Games. League of Legends et les propriétés associées appartiennent à Riot Games.
