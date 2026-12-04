mock_provider "scaleway" {}

variables {
  project_id  = "11111111-2222-3333-4444-555555555555"
  equipe      = "equipe-test"
  version_k8s = "1.37.2"
  db_password = "Test-Password-12345"
}

run "cluster_and_single_worker" {
  command = plan
  assert {
    condition = (
      scaleway_k8s_cluster.lol.name == "lol-equipe-test"
      && scaleway_k8s_cluster.lol.type == "kapsule"
      && scaleway_k8s_cluster.lol.cni == "cilium"
      && scaleway_k8s_cluster.lol.project_id == var.project_id
      && !scaleway_k8s_cluster.lol.delete_additional_resources
    )
    error_message = "Le cluster doit suivre la page 19 (kapsule, cilium, projet explicite)."
  }
  assert {
    condition     = scaleway_vpc_private_network.tp.name == "pn-equipe-test" && scaleway_vpc_private_network.tp.project_id == var.project_id
    error_message = "Le réseau privé doit porter le nom de l'équipe et le projet explicite."
  }
  assert {
    condition = (
      scaleway_k8s_pool.workers.node_type == "DEV1-M"
      && scaleway_k8s_pool.workers.size == 1
      && !scaleway_k8s_pool.workers.autoscaling
      && scaleway_k8s_pool.workers.root_volume_type == "l_ssd"
      && !scaleway_k8s_pool.workers.public_ip_disabled
    )
    error_message = "Un seul worker DEV1-M, sans autoscaling, disque local et IP publique (ExternalIP pour MediaMTX)."
  }
}

run "private_database_and_registry" {
  command = plan
  assert {
    condition = (
      scaleway_rdb_instance.db.node_type == "DB-DEV-S"
      && scaleway_rdb_instance.db.volume_type == "lssd"
      && !scaleway_rdb_instance.db.is_ha_cluster
      && length(scaleway_rdb_instance.db.private_network) == 1
      && length(scaleway_rdb_instance.db.load_balancer) == 0
      && scaleway_rdb_instance.db.project_id == var.project_id
    )
    error_message = "PostgreSQL doit rester privé (réseau du cluster, sans point d'accès public), DB-DEV-S, disque local."
  }
  assert {
    condition     = scaleway_registry_namespace.images.name == "lol-equipe-test" && !scaleway_registry_namespace.images.is_public
    error_message = "Le registre de l'équipe doit être privé."
  }
}

run "worker_ports" {
  command = plan
  assert {
    condition = (
      length(scaleway_instance_security_group_rules.workers.inbound_rule) == 5
      && alltrue([for rule in scaleway_instance_security_group_rules.workers.inbound_rule : rule.action == "accept" && contains([80, 443, 8189, 30080], rule.port)])
    )
    error_message = "Seuls 80, 443, 8189 (TCP et UDP) et 30080 doivent être ouverts sur le worker."
  }
}

run "reject_weak_db_password" {
  command = plan
  variables {
    db_password = "motdepassefaible"
  }
  expect_failures = [var.db_password]
}

run "reject_bad_version" {
  command = plan
  variables {
    version_k8s = "latest"
  }
  expect_failures = [var.version_k8s]
}

run "reject_bad_team" {
  command = plan
  variables {
    equipe = "Equipe Test"
  }
  expect_failures = [var.equipe]
}
