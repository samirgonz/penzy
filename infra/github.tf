# The identity penzy's GitHub workflows sign in as, with no secret: GitHub's OIDC token
# for the repository's environment is exchanged for an Entra token of this identity.
# It can push and pull images (api.yml) and list the Static Web App's deployment token
# (web.yml), and do nothing else.
module "github_identity" {
  source  = "Azure/avm-res-managedidentity-userassignedidentity/azurerm"
  version = "0.6.0"

  name                = "id-${local.name}-github"
  location            = module.resource_group.location
  resource_group_name = module.resource_group.name
  tags                = local.tags
  enable_telemetry    = var.enable_telemetry
}

# Only runs that use the GitHub environment named after this one (dev) can sign in, and
# an environment can require approval or limit which branches deploy.
resource "azapi_resource" "github_federation" {
  type      = "Microsoft.ManagedIdentity/userAssignedIdentities/federatedIdentityCredentials@2023-01-31"
  name      = "github-${var.environment}"
  parent_id = module.github_identity.resource_id

  body = {
    properties = {
      issuer    = "https://token.actions.githubusercontent.com"
      subject   = "repo:${var.github_repository}:environment:${var.environment}"
      audiences = ["api://AzureADTokenExchange"]
    }
  }
}
