terraform {
  required_version = ">= 1.10, < 2.0"
  required_providers {
    scaleway = {
      source  = "scaleway/scaleway"
      version = "2.89.0"
    }
  }
}

provider "scaleway" {
  project_id      = var.project_id
  organization_id = var.organization_id
  zone            = "fr-par-1"
  region          = "fr-par"
}
