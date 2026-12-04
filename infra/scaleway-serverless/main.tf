locals {
  name  = "lol-watch-${var.team_id}"
  image = "${scaleway_registry_namespace.team.endpoint}/lol-watch-web:${var.image_tag}"
}

# Phase 1 : registre privé et namespace Serverless de l'équipe.
resource "scaleway_registry_namespace" "team" {
  name       = local.name
  project_id = var.project_id
  region     = var.region
  is_public  = false
}

resource "scaleway_container_namespace" "team" {
  name       = local.name
  project_id = var.project_id
  region     = var.region
}

# Phase 2 : conteneur web, une fois l'image poussée dans le registre.
# max_scale reste à 1 : les sessions vivent en mémoire et sur le disque éphémère d'une seule instance.
resource "scaleway_container" "web" {
  count = var.deploy_web ? 1 : 0

  name                   = "lol-watch-web"
  namespace_id           = scaleway_container_namespace.team.id
  image                  = local.image
  port                   = 8080
  cpu_limit              = 400
  memory_limit_bytes     = 536000000 # 512 Mio arrondis par l API Scaleway (sinon derive au second plan)
  min_scale              = var.min_scale
  max_scale              = 1
  privacy                = var.container_privacy
  https_connections_only = true

  environment_variables = merge(
    { SESSIONS_FILE = "/app/data/sessions.json" },
    var.media_url == null ? {} : { MEDIAMTX_PUBLIC_URL = var.media_url },
  )
  secret_environment_variables = var.app_secrets
}
