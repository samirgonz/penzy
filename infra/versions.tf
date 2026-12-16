terraform {
  # Azure Verified Modules need 1.11 or newer. Spacelift runs this with OpenTofu,
  # because it only offers Terraform up to 1.5.7 (the last open-source release).
  required_version = ">= 1.11.0, < 2.0.0"

  required_providers {
    # AVM modules still pin azurerm below 5.0, so the whole stack stays on 4.x.
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 4.81"
    }
    azapi = {
      source  = "Azure/azapi"
      version = "~> 2.12"
    }
    random = {
      source  = "hashicorp/random"
      version = "~> 3.6"
    }
  }

  # No backend block on purpose: Spacelift stores and locks the state.
  # To run locally instead, add an azurerm backend pointing at a storage account.
}
