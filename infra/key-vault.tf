# https://registry.terraform.io/modules/Azure/avm-res-keyvault-vault/azurerm
module "key_vault" {
  source  = "Azure/avm-res-keyvault-vault/azurerm"
  version = "0.13.2"

  name                       = "kv-${local.flat}"
  location                   = module.resource_group.location
  parent_id                  = module.resource_group.resource_id
  tenant_id                  = data.azurerm_client_config.current.tenant_id
  sku_name                   = "standard"
  purge_protection_enabled   = local.key_vault_purge_protection # can't be turned off once on
  soft_delete_retention_days = 7

  # No VNet in the MVP: the API reaches Key Vault over the public endpoint,
  # and RBAC decides who can read secrets.
  network_acls = {
    bypass         = "AzureServices"
    default_action = "Allow"
  }

  role_assignments = {
    deployer_kv_admin = {
      role_definition_id_or_name = "Key Vault Administrator"
      principal_id               = data.azurerm_client_config.current.object_id
    }
    api_kv_secrets = {
      role_definition_id_or_name = "Key Vault Secrets User"
      principal_id               = module.api_identity.principal_id
      principal_type             = "ServicePrincipal"
    }
  }

  tags             = local.tags
  enable_telemetry = var.enable_telemetry
}
