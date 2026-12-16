# https://registry.terraform.io/modules/Azure/avm-res-resources-resourcegroup/azurerm
module "resource_group" {
  source  = "Azure/avm-res-resources-resourcegroup/azurerm"
  version = "0.5.0"

  name             = "rg-${local.name}"
  location         = var.location
  tags             = local.tags
  enable_telemetry = var.enable_telemetry
}
