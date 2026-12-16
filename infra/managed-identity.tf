# One user-assigned identity for the API: pulls images, reads Key Vault, signs in to SQL.
# https://registry.terraform.io/modules/Azure/avm-res-managedidentity-userassignedidentity/azurerm
module "api_identity" {
  source  = "Azure/avm-res-managedidentity-userassignedidentity/azurerm"
  version = "0.6.0"

  name                = "id-${local.name}-api"
  location            = module.resource_group.location
  resource_group_name = module.resource_group.name
  tags                = local.tags
  enable_telemetry    = var.enable_telemetry
}
