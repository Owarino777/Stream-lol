output "public_ip" {
  value = scaleway_instance_ip.public.address
}
output "application_url" {
  value = "https://${local.app_domain}"
}
output "media_url" {
  value = "https://${local.media_domain}"
}
output "ssh_command" {
  value = "ssh deployer@${scaleway_instance_ip.public.address}"
}
