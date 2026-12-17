output "web_url" {
  description = "Front end."
  value       = "https://${module.static_web_app.resource_uri}"
}

output "api_url" {
  description = "API base URL."
  value       = module.container_app_api.fqdn_url
}

output "acr_login_server" {
  value = module.container_registry.login_server
}

output "github_client_id" {
  description = "Set as the AZURE_CLIENT_ID variable of the GitHub environment the API workflow uses."
  value       = module.github_identity.client_id
}

output "tenant_id" {
  description = "Set as the AZURE_TENANT_ID variable of the GitHub environment."
  value       = data.azurerm_client_config.current.tenant_id
}

output "sql_server_fqdn" {
  value = local.sql_server_fqdn
}

output "sql_database_name" {
  value = azapi_resource.sqldb.name
}

output "api_identity_name" {
  description = "Use this name in db/grant-api-identity.sql."
  value       = module.api_identity.resource_name
}

output "key_vault_uri" {
  value = module.key_vault.uri
}

output "static_web_app_id" {
  description = "Set as the SWA_RESOURCE_ID variable of the GitHub environment the web workflow uses."
  # Built from its parts: the module's resource_id is marked sensitive (the resource holds
  # the deployment key), but the ID itself isn't secret.
  value = "${module.resource_group.resource_id}/providers/Microsoft.Web/staticSites/${module.static_web_app.name}"
}

output "swa_deployment_token" {
  description = "Put this in the GitHub secret the Static Web Apps deploy action reads."
  value       = module.static_web_app.api_key
  sensitive   = true
}
