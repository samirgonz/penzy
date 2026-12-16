# Consumption-only environment: no workload profiles, no VNet, scales to zero.
# https://registry.terraform.io/modules/Azure/avm-res-app-managedenvironment/azurerm
module "container_app_environment" {
  source  = "Azure/avm-res-app-managedenvironment/azurerm"
  version = "0.6.0"

  name                    = "cae-${local.name}"
  location                = module.resource_group.location
  resource_group_name     = module.resource_group.name
  log_analytics_workspace = { resource_id = module.log_analytics.resource_id }
  zone_redundant          = false

  tags             = local.tags
  enable_telemetry = var.enable_telemetry
}
