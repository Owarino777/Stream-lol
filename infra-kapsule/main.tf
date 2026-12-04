# Page 19 : réseau privé, cluster Kapsule et un seul worker DEV1-M.
locals {
  tags = ["lol-watch", "training", "team:${var.equipe}"]
}

resource "scaleway_vpc_private_network" "tp" {
  name       = "pn-${var.equipe}"
  project_id = var.project_id
  region     = var.region
  tags       = local.tags
}

resource "scaleway_k8s_cluster" "lol" {
  name                        = "lol-${var.equipe}"
  type                        = "kapsule"
  cni                         = "cilium"
  version                     = var.version_k8s
  project_id                  = var.project_id
  region                      = var.region
  private_network_id          = scaleway_vpc_private_network.tp.id
  delete_additional_resources = false
  tags                        = local.tags
}

resource "scaleway_k8s_pool" "workers" {
  cluster_id  = scaleway_k8s_cluster.lol.id
  name        = "workers-${var.equipe}"
  node_type   = "DEV1-M"
  size        = 1
  autoscaling = false
  autohealing = true
  zone        = var.zone
  region      = var.region
  # Disque local : le compte du cours n'a pas le droit Block Storage (validé pour la VM le 4 décembre).
  root_volume_type    = "l_ssd"
  public_ip_disabled  = false
  wait_for_pool_ready = true
  tags                = local.tags
}
