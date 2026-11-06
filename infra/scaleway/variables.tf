variable "project_id" {
  description = "Identifiant du projet Scaleway. Les clés API passent par SCW_ACCESS_KEY et SCW_SECRET_KEY."
  type        = string
  validation {
    condition     = can(regex("^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$", var.project_id))
    error_message = "Indiquer un UUID de projet Scaleway."
  }
}

variable "organization_id" {
  description = "UUID de l'organisation de l'enseignant, à confirmer avant tout plan réel."
  type        = string
  validation {
    condition     = can(regex("^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$", var.organization_id))
    error_message = "Indiquer l'UUID de l'organisation attribuée pour ce TP."
  }
}

variable "team_id" {
  description = "Identifiant de l'équipe utilisé dans les noms et tags, sans valeur partagée par défaut."
  type        = string
  validation {
    condition     = can(regex("^[a-z0-9][a-z0-9-]{1,22}[a-z0-9]$", var.team_id))
    error_message = "Utiliser 3 à 24 lettres minuscules, chiffres ou tirets, sans tiret au début ni à la fin."
  }
}

variable "admin_cidr" {
  description = "Adresse IPv4 publique de l'administrateur au format x.x.x.x/32."
  type        = string
  validation {
    condition     = can(cidrhost(var.admin_cidr, 0)) && endswith(var.admin_cidr, "/32") && !strcontains(var.admin_cidr, ":")
    error_message = "L'accès SSH doit être limité à une adresse IPv4 /32."
  }
}

variable "zone" {
  description = "Zone attribuée à l'équipe, à confirmer avant le plan réel. Aucune zone implicite."
  type        = string
  validation {
    condition     = can(regex("^(fr-par|nl-ams|pl-waw)-[1-3]$", var.zone))
    error_message = "Indiquer une zone Scaleway de Paris, Amsterdam ou Varsovie ; vérifier sa disponibilité avant apply."
  }
}

variable "ssh_public_key_path" {
  description = "Chemin vers la clé publique Ed25519 .pub de l'équipe ; jamais vers la clé privée."
  type        = string
  validation {
    condition     = endswith(var.ssh_public_key_path, ".pub") && fileexists(pathexpand(var.ssh_public_key_path))
    error_message = "Indiquer le chemin d'un fichier .pub existant. Les chemins relatifs partent du dossier Terraform."
  }
  validation {
    condition     = can(regex("^ssh-ed25519 [A-Za-z0-9+/=]{64,}( [^\r\n]*)?$", trimspace(file(pathexpand(var.ssh_public_key_path)))))
    error_message = "Le fichier doit contenir une clé publique Ed25519 sur une seule ligne."
  }
}

variable "instance_type" {
  description = "Type imposé par l'enseignant. Toute autre taille est refusée pour ce TP."
  type        = string
  default     = "DEV1-M"
  validation {
    condition     = var.instance_type == "DEV1-M"
    error_message = "Ce TP autorise uniquement DEV1-M. Ne pas augmenter la taille sur le compte partagé."
  }
}

variable "source_bundle" {
  description = "Archive produite par scripts/package-cloud.ps1, relative à ce dossier."
  type        = string
  default     = "../../.tools/cloud-source.tar.gz"
}
