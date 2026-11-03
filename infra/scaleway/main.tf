resource "scaleway_instance_ip" "public" {
  type = "routed_ipv4"
}

resource "scaleway_instance_security_group" "web" {
  name                    = "lol-watch"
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
  app_domain   = "app.${scaleway_instance_ip.public.address}.sslip.io"
  media_domain = "video.${scaleway_instance_ip.public.address}.sslip.io"
  compose      = "/usr/bin/docker compose --env-file .env.public --env-file .env.secrets -f compose.yaml -f compose.https.yaml"
  unit         = <<-UNIT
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
  name              = "lol-watch"
  type              = var.instance_type
  image             = "ubuntu_noble"
  ip_id             = scaleway_instance_ip.public.id
  security_group_id = scaleway_instance_security_group.web.id
  tags              = ["lol-watch", "training"]
  user_data = {
    cloud-init = "#cloud-config\n${yamlencode({
      package_update = true
      packages       = ["docker.io", "docker-compose-v2"]
      disable_root   = true
      ssh_pwauth     = false
      users = [{
        name = "deployer", groups = ["sudo", "docker"], shell = "/bin/bash", lock_passwd = true,
        sudo = ["ALL=(ALL) NOPASSWD:ALL"], ssh_authorized_keys = [var.ssh_public_key]
      }]
      write_files = [
        {
          path    = "/opt/lol-watch/source.tar.gz", encoding = "b64", permissions = "0644",
          content = filebase64("${path.module}/${var.source_bundle}")
        },
        {
          path = "/opt/lol-watch/.env.public", permissions = "0644",
          content = join("\n", [
            "PUBLIC_IP=${scaleway_instance_ip.public.address}", "APP_DOMAIN=${local.app_domain}",
            "MEDIA_DOMAIN=${local.media_domain}", "MEDIAMTX_PUBLIC_URL=https://${local.media_domain}",
            "WEB_BIND=127.0.0.1", "MEDIA_BIND=127.0.0.1", ""
          ])
        },
        { path = "/etc/systemd/system/lol-watch.service", permissions = "0644", content = local.unit }
      ]
      runcmd = [
        ["systemctl", "enable", "--now", "docker"],
        ["tar", "-xzf", "/opt/lol-watch/source.tar.gz", "-C", "/opt/lol-watch"],
        ["chown", "-R", "deployer:deployer", "/opt/lol-watch"],
        ["systemctl", "daemon-reload"],
        ["systemctl", "enable", "lol-watch.service"]
      ]
    })}"
  }
}
