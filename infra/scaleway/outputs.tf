output "public_ip" {
  value = scaleway_instance_ip.public.address
}
output "application_url" {
  value = "https://${local.app_domain}"
}
output "web_url" {
  description = "URL HTTPS de l'application, nom demandé dans le support de cours."
  value       = "https://${local.app_domain}"
}
output "mediamtx_base_url" {
  description = "Base HTTPS du relais ; les chemins /session-ID, /whip et /whep s'y ajoutent."
  value       = "https://${local.media_domain}"
}
output "media_url" {
  value = "https://${local.media_domain}"
}
output "ssh_command" {
  value = "ssh deployer@${scaleway_instance_ip.public.address}"
}
