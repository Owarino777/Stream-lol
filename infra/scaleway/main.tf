resource "scaleway_instance_ip" "public" {
  type       = "routed_ipv4"
  project_id = var.project_id
  zone       = var.zone
  tags       = local.resource_tags
}

resource "scaleway_instance_security_group" "web" {
  name                    = local.resource_name
  project_id              = var.project_id
  zone                    = var.zone
  tags                    = local.resource_tags
  inbound_default_policy  = "drop"
  outbound_default_policy = "accept"
  stateful                = true
  inbound_rule {
    action   = "accept"
    protocol = "TCP"
    port     = 22
    ip_range = var.admin_cidr
  }
  dynamic "inbound_rule" {
    for_each = [80, 443, 8189]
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

locals {
  # Public key installed for the deployer user by cloud-init. No scaleway_iam_ssh_key: the
  # course API keys are not allowed to create IAM SSH keys (insufficient permissions).
  ssh_public_key = trimspace(file(pathexpand(var.ssh_public_key_path)))
  resource_name  = "lol-watch-${var.team_id}"
  resource_tags  = ["lol-watch", "training", "team:${var.team_id}"]
  app_domain     = "app.${scaleway_instance_ip.public.address}.sslip.io"
  media_domain   = "video.${scaleway_instance_ip.public.address}.sslip.io"
  compose        = "/usr/bin/docker compose --env-file .env.public --env-file .env.secrets -f compose.yaml -f compose.https.yaml"
  unit           = <<-UNIT
    [Unit]
    Description=LoL Watch web and video relay
    Requires=docker.service
    After=docker.service network-online.target
    ConditionPathExists=/opt/lol-watch/.env.secrets

    [Service]
    Type=oneshot
    RemainAfterExit=yes
    WorkingDirectory=/opt/lol-watch
    ExecStart=${local.compose} up --build -d --remove-orphans
    ExecStop=${local.compose} stop
    TimeoutStartSec=900

    [Install]
    WantedBy=multi-user.target
  UNIT
}

resource "scaleway_instance_server" "web" {
  name              = local.resource_name
  project_id        = var.project_id
  zone              = var.zone
  type              = var.instance_type
  image             = "ubuntu_noble"
  ip_id             = scaleway_instance_ip.public.id
  security_group_id = scaleway_instance_security_group.web.id
  tags              = local.resource_tags
  # Disque local de la VM (accord de l'enseignant le 4 decembre) : le compte du cours n'a pas
  # le droit Block Storage exige par le SBS de la page 13 (write volume refuse).
  root_volume {
    name                  = "${local.resource_name}-root"
    volume_type           = "l_ssd"
    size_in_gb            = 40
    delete_on_termination = true
  }
  user_data = {
    cloud-init = templatefile("${path.module}/cloud-init.yaml", {
      ssh_public_key       = local.ssh_public_key
      source_bundle_base64 = filebase64("${path.module}/${var.source_bundle}")
      systemd_unit         = local.unit
      public_environment = join("\n", [
        "PUBLIC_IP=${scaleway_instance_ip.public.address}", "APP_DOMAIN=${local.app_domain}",
        "MEDIA_DOMAIN=${local.media_domain}", "MEDIAMTX_PUBLIC_URL=https://${local.media_domain}",
        "WEB_BIND=127.0.0.1", "MEDIA_BIND=127.0.0.1", ""
      ])
    })
  }
}
