# Mentions et ressources tierces

[Retour au README](README.md)

## Riot Games

Le [site](src/LoLWatch.Web/wwwroot/index.html) affiche la mention suivante. Conservez-la à la publication.

> LoL Watch n’est pas approuvé par Riot Games et ne reflète pas les opinions de Riot Games. League of Legends et les propriétés associées appartiennent à Riot Games.

L’[agent](src/LoLWatch.Agent/LoLWatch.Agent.csproj) embarque le [certificat racine de Riot Games](src/LoLWatch.Agent/Infrastructure/riotgames.pem).
Il sert à [vérifier le certificat de l’API locale du jeu](src/LoLWatch.Agent/Infrastructure/GameCameraHandler.cs) pour les commandes de caméra.
Riot Games publie ce [certificat public](https://static.developer.riotgames.com/docs/lol/riotgames.pem) sur son portail développeur.

## Polices de caractères

LoL Watch distribue ces polices au format WOFF2 pour l’alphabet latin.
Les fichiers de licence SIL Open Font License 1.1 accompagnent les polices dans [wwwroot/fonts](src/LoLWatch.Web/wwwroot/fonts/).

| Police | Graisses | Titulaires | Licence |
| --- | --- | --- | --- |
| Cinzel | 600, 700 | Copyright 2020 The Cinzel Project Authors | [SIL OFL 1.1 de Cinzel](src/LoLWatch.Web/wwwroot/fonts/OFL-Cinzel.txt) |
| Inter | 400, 600, 700 | Copyright 2016 The Inter Project Authors | [SIL OFL 1.1 d’Inter](src/LoLWatch.Web/wwwroot/fonts/OFL-Inter.txt) |
