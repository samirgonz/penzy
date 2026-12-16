# https://registry.terraform.io/modules/Azure/avm-res-app-containerapp/azurerm
module "container_app_api" {
  source  = "Azure/avm-res-app-containerapp/azurerm"
  version = "0.10.0"

  name                                  = "ca-${local.name}-api"
  location                              = module.resource_group.location
  resource_group_name                   = module.resource_group.name
  resource_group_id                     = module.resource_group.resource_id
  container_app_environment_resource_id = module.container_app_environment.resource_id
  revision_mode                         = "Single"

  managed_identities = {
    user_assigned_resource_ids = [module.api_identity.resource_id]
  }

  registries = [{
    server   = module.container_registry.login_server
    identity = module.api_identity.resource_id
  }]

  ingress = {
    external_enabled = true
    target_port      = var.api_port
    transport        = "auto"
    traffic_weight = [{
      latest_revision = true
      percentage      = 100
    }]
  }

  template = {
    min_replicas = 0 # scale to zero: no cost while nobody is using it
    max_replicas = 2

    containers = [{
      name   = "api"
      image  = var.api_image
      cpu    = 0.25
      memory = "0.5Gi"

      env = [
        { name = "AZURE_CLIENT_ID", value = module.api_identity.client_id },
        { name = "SQL_SERVER", value = local.sql_server_fqdn },
        { name = "SQL_DATABASE", value = azapi_resource.sqldb.name },
        { name = "KEY_VAULT_URI", value = module.key_vault.uri },
        { name = "CORS_ORIGIN", value = "https://${module.static_web_app.resource_uri}" },
        { name = "AUTH_ISSUER", value = var.auth_issuer },
        { name = "AUTH_AUDIENCE", value = var.auth_audience },
      ]
    }]
  }

  tags             = local.tags
  enable_telemetry = var.enable_telemetry

  # The AcrPull role must exist before the first image pull.
  depends_on = [module.container_registry]
}
