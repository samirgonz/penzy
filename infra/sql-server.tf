# Entra-only authentication: there is no SQL password anywhere.
# https://registry.terraform.io/modules/Azure/avm-res-sql-server/azurerm
module "sql_server" {
  source  = "Azure/avm-res-sql-server/azurerm"
  version = "0.3.0"

  # The region is in the name: a failed create in canadacentral left
  # sql-penzy-dev-dvmuc reserved there, and Azure won't reuse a name across regions.
  name                          = "sql-${local.name}-${var.sql_location}-${random_string.suffix.result}"
  location                      = var.sql_location
  resource_group_name           = module.resource_group.name
  server_version                = "12.0"
  public_network_access_enabled = true # no VNet in the MVP; see README for the private-endpoint upgrade

  azuread_administrator = {
    login_username              = var.sql_admin_group_name
    object_id                   = var.sql_admin_object_id
    azuread_authentication_only = true
  }

  managed_identities = {
    system_assigned = true
  }

  # Container Apps on the Consumption plan have no fixed outbound IP, so the MVP
  # allows Azure services. Entra-only auth means a caller still needs a token for
  # an identity that has a database user.
  firewall_rules = {
    AllowAzureServices = {
      start_ip_address = "0.0.0.0"
      end_ip_address   = "0.0.0.0"
    }
  }

  # The database lives in sql-database.tf: the module can't use the free offer.

  tags             = local.tags
  enable_telemetry = var.enable_telemetry
}
