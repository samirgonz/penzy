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

  # The web workflow (.github/workflows/web.yml) lists the deployment token at deploy
  # time with this role, defined per environment in SamirSystemALZ (alz-penzy): read
  # this app and list its token, nothing else.
  role_assignments = {
    github_deployer = {
      role_definition_id_or_name = "penzy ${var.environment} Static Web App deployer"
      principal_id               = module.github_identity.principal_id
      principal_type             = "ServicePrincipal"
    }
  }

  tags             = local.tags
  enable_telemetry = var.enable_telemetry
}
