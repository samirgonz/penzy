# https://registry.terraform.io/modules/Azure/avm-res-containerregistry-registry/azurerm
module "container_registry" {
  source  = "Azure/avm-res-containerregistry-registry/azurerm"
  version = "0.9.0"

  name                    = "acr${local.flat}"
  location                = module.resource_group.location
  resource_group_name     = module.resource_group.name
  sku                     = "Basic" # about $5 a month; zone redundancy and retention need Premium
  admin_enabled           = false
  zone_redundancy_enabled = false

  role_assignments = {
    api_acr_pull = {
      role_definition_id_or_name = "AcrPull"
      principal_id               = module.api_identity.principal_id
      principal_type             = "ServicePrincipal"
    }
    github_acr_push = {
      role_definition_id_or_name = "AcrPush"
      principal_id               = module.github_identity.principal_id
      principal_type             = "ServicePrincipal"
    }
  }

  tags             = local.tags
  enable_telemetry = var.enable_telemetry
}
