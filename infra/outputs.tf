output "web_url" {
  description = "Front end."
  value       = "https://${azurerm_static_web_app.web.default_host_name}"
}

output "api_url" {
  description = "API base URL."
  value       = "https://${azurerm_container_app.api.ingress[0].fqdn}"
}

output "acr_login_server" {
  value = azurerm_container_registry.main.login_server
}

output "sql_server_fqdn" {
  value = azurerm_mssql_server.main.fully_qualified_domain_name
}

output "sql_database_name" {
  value = azapi_resource.sqldb.name
}

output "api_identity_name" {
  description = "Use this name in db/grant-api-identity.sql."
  value       = azurerm_user_assigned_identity.api.name
}

output "key_vault_uri" {
  value = azurerm_key_vault.main.vault_uri
}

output "swa_deployment_token" {
  description = "Put this in the GitHub secret the Static Web Apps deploy action reads."
  value       = azurerm_static_web_app.web.api_key
  sensitive   = true
}
