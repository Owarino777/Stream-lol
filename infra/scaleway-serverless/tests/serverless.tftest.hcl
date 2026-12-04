mock_provider "scaleway" {
  mock_resource "scaleway_registry_namespace" {
    defaults = { endpoint = "rg.fr-par.scw.cloud/lol-watch-equipe-test" }
  }
  mock_resource "scaleway_container" {
    defaults = { public_endpoint = "lolwatchequipetest-lol-watch-web.functions.fnc.fr-par.scw.cloud" }
  }
}

variables {
  project_id = "11111111-2222-3333-4444-555555555555"
  team_id    = "equipe-test"
  region     = "fr-par"
}

run "phase1_registry_and_namespace_only" {
  command = plan

  assert {
    condition     = length(scaleway_container.web) == 0
    error_message = "La phase 1 ne doit pas créer de conteneur."
  }
  assert {
    condition     = scaleway_registry_namespace.team.name == "lol-watch-equipe-test" && scaleway_registry_namespace.team.is_public == false
    error_message = "Le registre doit être privé et nommé pour l'équipe."
  }
  assert {
    condition     = scaleway_container_namespace.team.name == "lol-watch-equipe-test" && scaleway_container_namespace.team.region == "fr-par"
    error_message = "Le namespace doit être nommé pour l'équipe dans la région choisie."
  }
  assert {
    condition     = output.web_url == null
    error_message = "Aucune URL web en phase 1."
  }
}

run "phase2_web_container" {
  command = apply

  variables {
    deploy_web = true
    media_url  = "https://video.example.org"
    app_secrets = {
      RIOT_API_KEY           = "test-riot-placeholder"
      ADMIN_TOKEN            = "test-admin-placeholder"
      AGENT_TOKEN            = "test-agent-placeholder"
      MEDIAMTX_PUBLISH_TOKEN = "test-media-placeholder"
    }
  }

  assert {
    condition     = scaleway_container.web[0].image == "rg.fr-par.scw.cloud/lol-watch-equipe-test/lol-watch-web:tp-serverless" && scaleway_container.web[0].port == 8080
    error_message = "Le conteneur doit utiliser l'image du registre de l'équipe et le port 8080."
  }
  assert {
    condition     = scaleway_container.web[0].max_scale == 1 && scaleway_container.web[0].min_scale == 1
    error_message = "Une seule instance, maintenue active par défaut pendant la démo."
  }
  assert {
    condition     = scaleway_container.web[0].https_connections_only && scaleway_container.web[0].privacy == "public"
    error_message = "Endpoint HTTPS uniquement, public par défaut (authentification de l'application)."
  }
  assert {
    condition     = scaleway_container.web[0].environment_variables["MEDIAMTX_PUBLIC_URL"] == "https://video.example.org"
    error_message = "L'URL du relais doit être transmise au web."
  }
  assert {
    condition     = !contains(keys(scaleway_container.web[0].environment_variables), "ADMIN_TOKEN")
    error_message = "Les jetons ne doivent pas apparaître dans les variables non secrètes."
  }
  assert {
    condition     = output.web_url == "https://lolwatchequipetest-lol-watch-web.functions.fnc.fr-par.scw.cloud"
    error_message = "web_url doit pointer vers le domaine HTTPS du conteneur."
  }
}

run "reject_phase2_without_secrets" {
  command = plan
  variables {
    deploy_web = true
  }
  expect_failures = [var.app_secrets]
}

run "reject_short_or_duplicate_tokens" {
  command = plan
  variables {
    app_secrets = {
      RIOT_API_KEY           = "riot"
      ADMIN_TOKEN            = "same-token-0123456789"
      AGENT_TOKEN            = "same-token-0123456789"
      MEDIAMTX_PUBLISH_TOKEN = "short"
    }
  }
  expect_failures = [var.app_secrets]
}

run "reject_http_media_url" {
  command = plan
  variables {
    media_url = "http://video.example.org/"
  }
  expect_failures = [var.media_url]
}

run "reject_placeholder_project" {
  command = plan
  variables {
    project_id = "00000000-0000-0000-0000-000000000000"
  }
  expect_failures = [var.project_id]
}

run "reject_invalid_region" {
  command = plan
  variables {
    region = "us-east-1"
  }
  expect_failures = [var.region]
}

run "reject_latest_tag" {
  command = plan
  variables {
    image_tag = "latest"
  }
  expect_failures = [var.image_tag]
}
