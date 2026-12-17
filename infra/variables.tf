variable "project" {
  description = "Short project name used in resource names."
  type        = string
  default     = "penzy"
}

variable "environment" {
  description = "Environment name: dev, uat or prod. Only dev runs without Key Vault purge protection."
  type        = string
  default     = "dev"

  validation {
    condition     = contains(["dev", "uat", "prod"], var.environment)
    error_message = "environment must be dev, uat or prod."
  }
}

variable "location" {
  description = "Region for everything except the SQL server and the Static Web App."
  type        = string
  default     = "canadacentral"
}

variable "sql_location" {
  description = <<-EOT
    Region for the SQL server and database. canadaeast, because Azure restricts new
    SQL servers in canadacentral for this subscription ("Provisioning is restricted in
    this region"). The API reaches it across regions (about 10-15 ms more per query).
  EOT
  type        = string
  default     = "canadaeast"
}

variable "swa_location" {
  description = "Static Web Apps only run in a few regions (westus2, centralus, eastus2, westeurope, eastasia)."
  type        = string
  default     = "westus2"
}

variable "sql_admin_group_name" {
  description = "Display name of the Entra ID group (or user) that administers Azure SQL."
  type        = string
}

variable "sql_admin_object_id" {
  description = "Object ID of that Entra ID group (or user)."
  type        = string
}

variable "api_image" {
  description = "Container image for the API. The default is a public placeholder until the real image is pushed to ACR."
  type        = string
  default     = "mcr.microsoft.com/k8se/quickstart:latest"
}

variable "api_port" {
  description = "Port the API container listens on. The placeholder image uses 80; set 8080 for the real API."
  type        = number
  default     = 80
}

variable "auth_issuer" {
  description = "OIDC issuer of the Entra External ID tenant, e.g. https://<tenant-id>.ciamlogin.com/<tenant-id>/v2.0. Leave empty until the tenant exists."
  type        = string
  default     = ""
}

variable "auth_audience" {
  description = "Application ID URI or client ID of the API app registration in the External ID tenant."
  type        = string
  default     = ""
}

variable "github_repository" {
  description = <<-EOT
    The repository whose API workflow may push images, as it appears in GitHub's OIDC
    subject claim. GitHub now includes the owner and repository IDs
    (owner@ownerId/repo@repoId); copy it from the "presented assertion subject" in a
    failed sign-in if the repository moves.
  EOT
  type        = string
  default     = "samirgonz@85024125/penzy@1499874620"
}

variable "budget_amount" {
  description = "Monthly budget for the resource group in the subscription's currency."
  type        = number
  default     = 20
}

variable "budget_emails" {
  description = "Who gets the budget alerts."
  type        = list(string)
}

variable "tags" {
  description = "Extra tags for every resource."
  type        = map(string)
  default     = {}
}

variable "enable_telemetry" {
  type        = bool
  default     = false
  description = "Send Azure Verified Modules usage telemetry to Microsoft. Off by default."
}
