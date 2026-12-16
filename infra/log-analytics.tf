# https://registry.terraform.io/modules/Azure/avm-res-operationalinsights-workspace/azurerm
# Pinned to 0.5.0: later versions need Terraform 1.16, which OpenTofu doesn't match yet.
module "log_analytics" {
  source  = "Azure/avm-res-operationalinsights-workspace/azurerm"
  version = "0.5.0"

  name                = "log-${local.name}"
  location            = module.resource_group.location
  resource_group_name = module.resource_group.name

  log_analytics_workspace_sku               = "PerGB2018"
  log_analytics_workspace_retention_in_days = 30
  log_analytics_workspace_daily_quota_gb    = 0.5 # hard cap so logs can't run up the bill

  # No private link in the MVP, so ingestion and queries go over the public endpoint.
  log_analytics_workspace_internet_ingestion_enabled = true
  log_analytics_workspace_internet_query_enabled     = true

  tags             = local.tags
  enable_telemetry = var.enable_telemetry
}
