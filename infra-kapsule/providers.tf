# Les clés API passent par SCW_ACCESS_KEY et SCW_SECRET_KEY (scripts\terraform-scaleway.ps1 -Module kapsule).
provider "scaleway" {
  project_id = var.project_id
  region     = var.region
  zone       = var.zone
}
