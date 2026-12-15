# Déployer LoL Watch sur Scaleway Kapsule

[Accueil](../README.md) · [Première installation et essai local](REPRENDRE-LE-PROJET.md) · [Référence Kubernetes](DEPLOIEMENT-KUBERNETES.md)

## Avant de commencer

Le cluster Kapsule héberge le site et les relais vidéo. Une base PostgreSQL managée conserve les sessions sur le réseau privé du cluster. Le jeu et OBS restent sur le poste de diffusion. Les ressources cloud peuvent être facturées dès leur création et jusqu’à leur [suppression](#supprimer-le-déploiement), même si le code invité expire.

Les commandes de cette page sont celles de Windows. Sur **Mac ou Linux**, suivez le [guide des lanceurs PowerShell 7](DEPLOYER-DEPUIS-MAC-LINUX.md). Gardez le même poste et le même clone Git jusqu’à la suppression. Vérifiez [le projet, les quotas et le fichier `terraform.tfvars`](REPRENDRE-LE-PROJET.md#préparer-kapsule). Démarrez Docker Desktop en mode Linux. Ouvrez PowerShell à la racine du dépôt.

## Démarrer

```powershell
.\cloud\demarrer.cmd
```

1. Prévoyez 20 min environ. Saisissez les deux clés Scaleway et le mot de passe PostgreSQL. Gardez-les pour la suppression. Répondez **O** pour générer les jetons. Saisissez la clé Riot et le mot de passe Grafana.
2. Relisez le plan. Sur un projet neuf, confirmez par **O** uniquement les six ajouts attendus, sans changement ni suppression.
3. Une fois le site prêt, transmettez le **code invité** en privé dans les 120 s suivant sa copie. Appuyez ensuite sur Entrée pour copier le **jeton admin**. Collez-le dans l’administration du site dans les 120 s suivantes. Gardez-le pour vous.

## Lancer une observation

Ouvrez LoL, OBS et le [lanceur](OBSERVER-UNE-PARTIE.md). Collez le code invité valable 4 h. Entrez le Riot ID d’un ami en partie. À **Diffusion en cours**, scannez le QR et vérifiez la carte et le son. Toute personne ayant le lien peut agir sur la caméra.

## Mettre à jour

```powershell
.\cloud\mettre-a-jour.cmd
```

La [mise à jour](DEPLOIEMENT-KUBERNETES.md#mettre-à-jour-le-déploiement) publie le site du commit courant et utilise les manifestes locaux. Elle conserve les accès et leur échéance. Gardez le lecteur ouvert. Vérifiez la même session après **Mise à jour terminée**. Si MediaMTX doit être remplacé, attendez la fin des directs.

### Si le certificat du site est bloqué

Caddy réutilise ses [certificats sauvegardés dans le cluster](DEPLOIEMENT-KUBERNETES.md#certificats-https). Gardez le cluster et évitez les redémarrages en boucle. Si Let’s Encrypt refuse le nom du **site**, attendez le délai indiqué ou, **hors diffusion**, choisissez un préfixe de 1 à 8 minuscules ASCII ou chiffres.

```powershell
.\cloud\mettre-a-jour.cmd -Domaine live
```

Le site devient `applive-IP.sslip.io`. Le changement remplace les relais pour autoriser cette origine. La vidéo et la supervision gardent leurs noms. Après le contrôle HTTPS, [renouvelez le code invité](DEPLOIEMENT-KUBERNETES.md#donner-laccès-au-poste-de-diffusion) avec `.\scripts\access-code.ps1` et transmettez-le en privé. Chaque poste doit [rouvrir le lanceur avec le nouveau code](OBSERVER-UNE-PARTIE.md#dépannage). Si le premier démarrage a échoué avant la remise des accès, suivez la [procédure de reprise](REPRENDRE-LE-PROJET.md#changer-le-nom-du-site).

## Supprimer le déploiement

Arrêtez les directs avec **S** dans le lanceur ou **Arrêter** sur le site. Vérifiez OBS et LoL. **Même après un démarrage partiel**, lancez la suppression.

```powershell
.\cloud\supprimer.cmd
```

1. Ressaisissez les accès Scaleway et PostgreSQL. Le script tente de retirer la supervision avant la confirmation. Relisez le plan. À la question **Supprimer le déploiement ? (O/N)**, répondez **O** pour supprimer la sauvegarde HTTPS et l’infrastructure. **N** conserve la sauvegarde et laisse les ressources facturables en place.
2. Attendez **State Terraform vide** et **Déploiement terminé**. [Vérifiez que le coût récurrent est nul](REPRENDRE-LE-PROJET.md#contrôler-la-facturation).

## En cas de problème

- **Cluster actif** — Choisissez **O** pour le mettre à jour. **N** poursuit un démarrage complet qui peut interrompre les directs et renouveler le code invité.
- **Échec** — Notez l’étape, gardez le dossier et suivez [la reprise après incident](REPRENDRE-LE-PROJET.md#reprendre-après-un-échec).
