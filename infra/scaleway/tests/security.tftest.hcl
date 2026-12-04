mock_provider "scaleway" {}

# Known public IP during plan, so the rendered cloud-init (which embeds it) can be checked.
override_resource {
  target          = scaleway_instance_ip.public
  override_during = plan
  values = {
    address = "203.0.113.20"
  }
}

variables {
  project_id          = "00000000-0000-0000-0000-000000000000"
  organization_id     = "00000000-0000-0000-0000-000000000000"
  team_id             = "equipe-test"
  admin_cidr          = "203.0.113.10/32"
  zone                = "fr-par-1"
  ssh_public_key_path = "tests/fixtures/team.pub"
}

run "secure_vm_plan" {
  command = plan
  assert {
    condition     = scaleway_instance_security_group.web.inbound_default_policy == "drop"
    error_message = "Les accès entrants doivent être refusés par défaut."
  }
  assert {
    condition = alltrue([
      for rule in scaleway_instance_security_group.web.inbound_rule :
      rule.port != "22" || rule.ip_range == var.admin_cidr
    ])
    error_message = "SSH doit être limité à l'adresse administrateur."
  }
  assert {
    condition     = scaleway_instance_server.web.image == "ubuntu_noble"
    error_message = "La VM doit utiliser l'image Linux prévue."
  }
  assert {
    condition     = scaleway_instance_server.web.type == "DEV1-M"
    error_message = "Le TP doit rester sur le type DEV1-M imposé."
  }
  assert {
    condition = (
      scaleway_instance_server.web.root_volume[0].size_in_gb == 20
      && scaleway_instance_server.web.root_volume[0].volume_type == "sbs_volume"
      && scaleway_instance_server.web.root_volume[0].sbs_iops == 5000
      && scaleway_instance_server.web.root_volume[0].delete_on_termination
    )
    error_message = "Le disque doit rester à 20 Go / 5000 IOPS et être supprimé avec la VM."
  }
  assert {
    condition = (
      scaleway_instance_server.web.project_id == var.project_id
      && scaleway_instance_ip.public.project_id == var.project_id
      && scaleway_instance_security_group.web.project_id == var.project_id
      && scaleway_instance_server.web.name == "lol-watch-${var.team_id}"
      && scaleway_instance_security_group.web.name == "lol-watch-${var.team_id}"
    )
    error_message = "Les ressources doivent utiliser le projet explicite et les noms de l'équipe."
  }
  assert {
    condition = (
      strcontains(scaleway_instance_server.web.user_data["cloud-init"], trimspace(file(var.ssh_public_key_path)))
      && scaleway_instance_server.web.zone == var.zone
      && scaleway_instance_ip.public.zone == var.zone
      && scaleway_instance_security_group.web.zone == var.zone
    )
    error_message = "La clé doit rester publique et les ressources doivent utiliser la zone choisie."
  }
}

run "reject_unapproved_instance" {
  command = plan
  variables {
    instance_type = "GPU-UNAPPROVED"
  }
  expect_failures = [var.instance_type]
}

run "reject_default_instance_size" {
  command = plan
  variables {
    instance_type = "DEV1-S"
  }
  expect_failures = [var.instance_type]
}

run "reject_missing_team" {
  command = plan
  variables {
    team_id = ""
  }
  expect_failures = [var.team_id]
}

run "reject_invalid_zone" {
  command = plan
  variables {
    zone = "not-a-zone"
  }
  expect_failures = [var.zone]
}

run "reject_private_key_path" {
  command = plan
  variables {
    ssh_public_key_path = "tests/fixtures/team"
  }
  expect_failures = [var.ssh_public_key_path]
}
