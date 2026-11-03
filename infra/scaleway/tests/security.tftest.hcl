mock_provider "scaleway" {}

variables {
  project_id     = "00000000-0000-0000-0000-000000000000"
  admin_cidr     = "203.0.113.10/32"
  ssh_public_key = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIMWvuE7m5NbVfeMxQZ0tV73m3P0kBUK7sUDvFj7Jmvdy test-only"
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
}
