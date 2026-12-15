variable "project_id" {
  description = "UUID du projet Scaleway qui héberge le cluster."
  type        = string
  validation {
    condition     = can(regex("^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$", var.project_id))
    error_message = "Indiquer un UUID de projet Scaleway."
  }
}

variable "equipe" {
  description = "Identifiant de l'équipe utilisé pour nommer les ressources."
  type        = string
  validation {
    condition     = can(regex("^[a-z0-9][a-z0-9-]{1,22}[a-z0-9]$", var.equipe))
    error_message = "Utiliser 3 à 24 lettres minuscules, chiffres ou tirets."
  }
}

variable "version_k8s" {
  description = "Version Kubernetes disponible chez Scaleway (console Kapsule ou scw k8s version list), par exemple 1.37.4."
  type        = string
  validation {
    condition     = can(regex("^1[.][0-9]{2}([.][0-9]+)?$", var.version_k8s))
    error_message = "Indiquer une version du type 1.32 ou 1.32.3."
  }
}

variable "region" {
  description = "Région du cluster et du réseau privé."
  type        = string
  default     = "fr-par"
  validation {
    condition     = contains(["fr-par", "nl-ams", "pl-waw"], var.region)
    error_message = "Indiquer fr-par, nl-ams ou pl-waw."
  }
}

variable "zone" {
  description = "Zone du pool de workers, dans la région choisie."
  type        = string
  default     = "fr-par-1"
  validation {
    condition     = can(regex("^(fr-par|nl-ams|pl-waw)-[1-3]$", var.zone))
    error_message = "Indiquer une zone du type fr-par-1."
  }
}

variable "db_engine" {
  description = "Moteur PostgreSQL managé, à confirmer dans la console Databases si refusé."
  type        = string
  default     = "PostgreSQL-16"
  validation {
    condition     = can(regex("^PostgreSQL-1[4-9]$", var.db_engine))
    error_message = "Indiquer PostgreSQL-14 à PostgreSQL-19."
  }
}

# null conserve la configuration native du fournisseur pour les usages hors lanceur.
variable "scw_access_key" {
  type      = string
  sensitive = true
  ephemeral = true
  default   = null
}

variable "scw_secret_key" {
  type      = string
  sensitive = true
  ephemeral = true
  default   = null
}

variable "db_password" {
  description = "Mot de passe de l'utilisateur PostgreSQL, saisi masqué par terraform-scaleway.ps1. Éphémère : jamais écrit dans le state ni dans le plan."
  type        = string
  sensitive   = true
  ephemeral   = true
  validation {
    condition = (
      length(var.db_password) >= 16 && length(var.db_password) <= 128
      && can(regex("^[A-Za-z0-9_-]+$", var.db_password))
      && can(regex("[A-Z]", var.db_password)) && can(regex("[a-z]", var.db_password))
      && can(regex("[0-9]", var.db_password)) && can(regex("[-_]", var.db_password))
    )
    error_message = "16 à 128 caractères parmi lettres, chiffres, - et _, avec au moins une majuscule, une minuscule, un chiffre et un - ou _."
  }
}
