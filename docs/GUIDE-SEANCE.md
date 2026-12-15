# Organiser une séance Kapsule

[Accueil](../README.md) · [Première installation et essai local](REPRENDRE-LE-PROJET.md) · [Référence Kubernetes](DEPLOIEMENT-KUBERNETES.md)

## Avant

Gardez le même PC Windows et le même clone Git jusqu’à la suppression. Vérifiez [projet, quotas et `terraform.tfvars`](REPRENDRE-LE-PROJET.md#préparer-kapsule). Démarrez Docker Desktop en mode Linux. Ouvrez PowerShell à la racine du dépôt.

## Démarrer

```powershell
.\demarrer-seance.cmd
```

1. Prévoyez 20 min environ. Saisissez les deux clés Scaleway et le mot de passe PostgreSQL. Gardez-les pour la fin. Répondez **O** pour générer les jetons. Saisissez la clé Riot et le mot de passe Grafana.
2. Relisez le plan. Sur un projet neuf, confirmez par **O** uniquement les six ajouts attendus, sans changement ni suppression.
3. Transmettez le **code invité** en privé sous 120 s. Appuyez ensuite sur Entrée pour copier le **jeton admin**. Collez-le sur le site sous 120 s. Gardez-le pour vous.

## Pendant

Ouvrez LoL, OBS et le [lanceur](INSTALLATION-PROF.md). Collez le code invité valable 4 h. Entrez le Riot ID d’un ami en partie. À **Diffusion en cours**, scannez le QR et vérifiez la carte et le son. Toute personne ayant le lien peut agir sur la caméra.

## Mettre à jour

```powershell
.\mettre-a-jour.cmd
```

Gardez le lecteur ouvert. Vérifiez la même session après **Mise à jour terminée**. Si MediaMTX doit être remplacé, attendez la fin des directs.

## Terminer

Arrêtez les directs avec **S** dans le lanceur ou **Arrêter** sur le site. Vérifiez OBS et LoL. **Même après un démarrage partiel**, lancez la suppression.

```powershell
.\terminer-seance.cmd
```

1. Ressaisissez les accès Scaleway et PostgreSQL. La supervision peut déjà être retirée. Relisez le plan et confirmez par **O**. **N** laisse les ressources facturables en place.
2. Attendez **State Terraform vide** et **Séance terminée**. [Vérifiez que le coût récurrent est nul](REPRENDRE-LE-PROJET.md#contrôler-la-facturation).

## En cas de problème

- **Cluster actif** — Choisissez **O** pour le mettre à jour. **N** poursuit un démarrage complet avec risque de coupure.
- **Échec** — Notez l’étape, gardez le dossier et suivez [la reprise après incident](REPRENDRE-LE-PROJET.md#reprendre-après-un-échec).
