output "cluster_id" {
  value = scaleway_k8s_cluster.lol.id
}

output "cluster_name" {
  value = scaleway_k8s_cluster.lol.name
}

output "pool_nodes" {
  description = "Noms et IP publiques des workers (ExternalIP à annoncer à MediaMTX, page 23)."
  value       = [for node in scaleway_k8s_pool.workers.nodes : { name = node.name, public_ip = node.public_ip }]
}

output "db_host" {
  description = "Adresse privée de PostgreSQL, à donner au script configure-k8s.ps1."
  value       = scaleway_rdb_instance.db.private_network[0].ip
}

output "db_port" {
  value = scaleway_rdb_instance.db.private_network[0].port
}

output "registry_endpoint" {
  value = scaleway_registry_namespace.images.endpoint
}
