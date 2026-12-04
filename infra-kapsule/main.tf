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

# Page 22 : PostgreSQL managé, joignable uniquement par le réseau privé du cluster (aucun point d'accès public).
resource "scaleway_rdb_instance" "db" {
  name           = "lol-db-${var.equipe}"
  node_type      = "DB-DEV-S"
  engine         = var.db_engine
  is_ha_cluster  = false
  disable_backup = true
  volume_type    = "lssd"
  user_name      = "lolwatch"
  # Mot de passe en écriture seule : envoyé à Scaleway, jamais conservé par Terraform.
  password_wo         = var.db_password
  password_wo_version = 1
  project_id          = var.project_id
  region              = var.region
  tags                = local.tags

  private_network {
    pn_id       = scaleway_vpc_private_network.tp.id
    enable_ipam = true
  }
}

# Page 20 : registre privé pour l'image du web (tag fixe), lu par le cluster via imagePullSecrets.
resource "scaleway_registry_namespace" "images" {
  name       = "lol-${var.equipe}"
  project_id = var.project_id
  region     = var.region
  is_public  = false
}

# Le groupe de sécurité créé par Kapsule pour le worker refuse tout en entrée et n'a aucune règle :
# ouvrir uniquement HTTP/HTTPS (Caddy, certificats Let's Encrypt), le média WebRTC 8189 (UDP et TCP)
# et le NodePort 30080 de la page 22. Supprimées avec le reste par terraform destroy.
resource "scaleway_instance_security_group_rules" "workers" {
  # Le pool renvoie un UUID nu ; la ressource attend « zone/uuid ».
  security_group_id = strcontains(scaleway_k8s_pool.workers.security_group_id, "/") ? scaleway_k8s_pool.workers.security_group_id : "${var.zone}/${scaleway_k8s_pool.workers.security_group_id}"

  dynamic "inbound_rule" {
    for_each = [80, 443, 8189, 30080]
    content {
      action   = "accept"
      protocol = "TCP"
      port     = inbound_rule.value
    }
  }
  inbound_rule {
    action   = "accept"
    protocol = "UDP"
    port     = 8189
  }
}
