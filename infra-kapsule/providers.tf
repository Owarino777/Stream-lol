# Les lanceurs fournissent les trois variables éphémères sur stdin à plan et apply.
provider "scaleway" {
  access_key = var.scw_access_key
  secret_key = var.scw_secret_key
  project_id = var.project_id
  region     = var.region
  zone       = var.zone
}
