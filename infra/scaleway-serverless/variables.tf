variable "project_id" {
  description = "Project ID Scaleway attribué à l'équipe. Les clés API passent par SCW_ACCESS_KEY et SCW_SECRET_KEY."
  type        = string
  nullable    = false
  validation {
    condition     = can(regex("^[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}$", var.project_id)) && var.project_id != "00000000-0000-0000-0000-000000000000"
    error_message = "Indiquer le Project ID Scaleway attribué à l'équipe."
  }
}

variable "team_id" {
  description = "Identifiant d'équipe utilisé dans les noms (registre, namespace)."
  type        = string
  nullable    = false
  validation {
    condition     = can(regex("^[a-z0-9][a-z0-9-]{1,22}[a-z0-9]$", var.team_id))
    error_message = "Utiliser 3 à 24 lettres minuscules, chiffres ou tirets, sans tiret au début ni à la fin."
  }
}

variable "region" {
  description = "Région Scaleway attribuée à l'équipe, sans valeur implicite."
  type        = string
  nullable    = false
  validation {
    condition     = contains(["fr-par", "nl-ams", "pl-waw"], var.region)
    error_message = "Indiquer fr-par, nl-ams ou pl-waw."
  }
}

variable "deploy_web" {
  description = "Phase 1 (false) : registre et namespace. Phase 2 (true), après docker push : conteneur web."
  type        = bool
  default     = false
  nullable    = false
}

variable "image_tag" {
  description = "Tag de l'image lol-watch-web poussée dans le registre de l'équipe."
  type        = string
  default     = "tp-serverless"
  nullable    = false
  validation {
    condition     = can(regex("^[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}$", var.image_tag)) && var.image_tag != "latest"
    error_message = "Indiquer un tag Docker explicite, différent de latest."
  }
}

variable "app_secrets" {
  description = "Secrets du web, fournis par TF_VAR_app_secrets en phase 2 uniquement. Ils sont stockés dans le state."
  type = object({
    RIOT_API_KEY           = string
    ADMIN_TOKEN            = string
    AGENT_TOKEN            = string
    MEDIAMTX_PUBLISH_TOKEN = string
  })
  sensitive = true
  default   = null
  validation {
    condition     = !var.deploy_web || var.app_secrets != null
    error_message = "deploy_web = true exige TF_VAR_app_secrets."
  }
  validation {
    condition = var.app_secrets == null ? true : alltrue([
      length(var.app_secrets.RIOT_API_KEY) > 0,
      alltrue([for token in [var.app_secrets.ADMIN_TOKEN, var.app_secrets.AGENT_TOKEN, var.app_secrets.MEDIAMTX_PUBLISH_TOKEN] : can(regex("^[A-Za-z0-9_-]{16,256}$", token))]),
      length(distinct([var.app_secrets.ADMIN_TOKEN, var.app_secrets.AGENT_TOKEN, var.app_secrets.MEDIAMTX_PUBLISH_TOKEN])) == 3,
    ])
    error_message = "Clé Riot non vide ; trois jetons distincts de 16 à 256 lettres, chiffres, tirets ou underscores."
  }
}

variable "media_url" {
  description = "Origine HTTPS publique du relais MediaMTX (hébergement à confirmer avec l'enseignant). Null : pas de lecture vidéo distante."
  type        = string
  default     = null
  validation {
    condition     = var.media_url == null ? true : can(regex("^https://[a-z0-9.-]+(:[0-9]{1,5})?$", var.media_url))
    error_message = "Indiquer une origine https://hote[:port], sans chemin ni barre finale."
  }
}

variable "container_privacy" {
  description = "public : endpoint HTTPS protégé par les jetons de l'application. private : jeton IAM Scaleway exigé, incompatible avec l'agent actuel."
  type        = string
  default     = "public"
  nullable    = false
  validation {
    condition     = contains(["public", "private"], var.container_privacy)
    error_message = "Indiquer public ou private."
  }
}

variable "min_scale" {
  description = "1 pendant la démo pour éviter les démarrages à froid ; 0 autorise la mise en veille (sessions perdues)."
  type        = number
  default     = 1
  nullable    = false
  validation {
    condition     = contains([0, 1], var.min_scale)
    error_message = "min_scale vaut 0 ou 1."
  }
}
