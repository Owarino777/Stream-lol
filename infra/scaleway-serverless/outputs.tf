output "registry_endpoint" {
  description = "Cible de docker login et docker push entre les deux phases."
  value       = scaleway_registry_namespace.team.endpoint
}

output "image" {
  description = "Référence complète à pousser avant la phase 2."
  value       = local.image
}

output "web_url" {
  description = "URL HTTPS du conteneur web (null en phase 1)."
  value       = var.deploy_web ? (startswith(scaleway_container.web[0].public_endpoint, "https://") ? scaleway_container.web[0].public_endpoint : "https://${scaleway_container.web[0].public_endpoint}") : null
}
