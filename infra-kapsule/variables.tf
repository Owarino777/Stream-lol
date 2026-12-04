variable "project_id" {
  description = "UUID du projet Scaleway de l'école."
  type        = string
  validation {
    condition     = can(regex("^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$", var.project_id))
    error_message = "Indiquer un UUID de projet Scaleway."
  }
}

variable "equipe" {
  description = "Identifiant de l'équipe (page 19), utilisé dans tous les noms."
  type        = string
  validation {
    condition     = can(regex("^[a-z0-9][a-z0-9-]{1,22}[a-z0-9]$", var.equipe))
    error_message = "Utiliser 3 à 24 lettres minuscules, chiffres ou tirets."
  }
}

variable "version_k8s" {
  description = "Version Kubernetes disponible chez Scaleway (console Kapsule ou scw k8s version list), par exemple 1.37.2 (console Kapsule, 4 décembre 2026)."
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
