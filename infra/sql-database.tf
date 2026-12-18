# Not an AVM module: neither azurerm nor the AVM SQL module can turn on the Azure SQL
# free offer, so this one resource uses azapi directly. The offer gives
# 100,000 vCore seconds and 32 GB a month at no cost. When the monthly allowance
# runs out the database pauses instead of billing.
resource "azapi_resource" "sqldb" {
  type      = "Microsoft.Sql/servers/databases@2023-08-01-preview"
  name      = "sqldb-${local.name}"
  parent_id = module.sql_server.resource_id
  location  = var.sql_location # must match the server
  tags      = local.tags

  body = {
    sku = {
      name     = "GP_S_Gen5" # Azure stores the size in capacity; "GP_S_Gen5_2" shows as a change on every plan
      tier     = "GeneralPurpose"
      family   = "Gen5"
      capacity = 2
    }
    properties = {
      useFreeLimit                     = true
      freeLimitExhaustionBehavior      = "AutoPause"
      autoPauseDelay                   = 60
      minCapacity                      = 0.5
      maxSizeBytes                     = 34359738368
      zoneRedundant                    = false
      requestedBackupStorageRedundancy = "Local"
    }
  }
}
