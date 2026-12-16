# Free tier. The front end calls the API directly (CORS); linking an API backend
# to the Static Web App needs the Standard tier, which isn't worth it yet.
# https://registry.terraform.io/modules/Azure/avm-res-web-staticsite/azurerm
module "static_web_app" {
  source  = "Azure/avm-res-web-staticsite/azurerm"
  version = "0.7.0"

  name                = "stapp-${local.name}"
  location            = var.swa_location
  resource_group_name = module.resource_group.name
  sku_tier            = "Free"
  sku_size            = "Free"

  tags             = local.tags
  enable_telemetry = var.enable_telemetry
}
