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
