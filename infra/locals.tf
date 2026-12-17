# Random suffix for names that must be globally unique.
resource "random_string" "suffix" {
  length  = 5
  upper   = false
  special = false
}

locals {
  name = "${var.project}-${var.environment}"
  flat = "${var.project}${var.environment}${random_string.suffix.result}" # for names that forbid dashes
  tags = merge({
    project     = var.project
    environment = var.environment
    managed_by  = "opentofu"
  }, var.tags)

  # Purge protection is off only in dev, so dev can be torn down and rebuilt with the
  # same vault name. The landing zone policy denies vaults without it everywhere else;
  # dev has a policy exemption (SamirSystemALZ, landing-zones/online/penzy).
  key_vault_purge_protection = var.environment != "dev"

  # Built from the name so it isn't marked sensitive like the module's full resource output.
  sql_server_fqdn = "${module.sql_server.resource_name}.database.windows.net"
}
