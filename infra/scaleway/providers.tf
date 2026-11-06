provider "scaleway" {
  project_id      = var.project_id
  organization_id = var.organization_id
  zone            = var.zone
  region          = try(regex("^(.+)-[0-9]+$", var.zone)[0], null)
}
