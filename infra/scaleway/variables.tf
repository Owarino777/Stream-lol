variable "project_id" {
  description = "Identifiant du projet Scaleway. Les clés API passent par SCW_ACCESS_KEY et SCW_SECRET_KEY."
  type        = string
  validation {
    condition     = can(regex("^[0-9a-fA-F-]{36}$", var.project_id))
    error_message = "Indiquer un UUID de projet Scaleway."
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

variable "ssh_public_key" {
  description = "Clé publique SSH de l'administrateur ; ne jamais fournir la clé privée."
  type        = string
  validation {
    condition     = can(regex("^ssh-ed25519 [A-Za-z0-9+/=]{64,}( [^\r\n]*)?$", var.ssh_public_key))
    error_message = "Utiliser une clé publique Ed25519 sur une seule ligne."
  }
}

variable "instance_type" {
  description = "Type de VM de démonstration, à vérifier dans le catalogue et la tarification Scaleway."
  type        = string
  default     = "DEV1-S"
}

variable "source_bundle" {
  description = "Archive produite par scripts/package-cloud.ps1, relative à ce dossier."
  type        = string
  default     = "../../.tools/cloud-source.tar.gz"
}
