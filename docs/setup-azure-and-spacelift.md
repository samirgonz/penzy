# Setting up Azure and Spacelift for Penzy

> **Now managed from SamirSystemALZ.** The `penzy-dev` stack, its `penzy-dev` Azure
> integration, its variables and its Azure roles are created by the SamirSystemALZ
> repo (`spacelift/` and `landing-zones/online/penzy/`); follow `spacelift/README.md`
> there. The penzy dev subscription (`sub-penzy-dev`) is created there too, with its
> resource providers registered. From this guide you still need **step 1** (SQL admin
> group) and **step 9** (first plan). Steps 2 to 8 are kept for reference only; don't
> do them by hand, or you'll end up with a second integration and stack.

These steps get Spacelift running the OpenTofu code in `infra/` against your Azure
subscription. Plan on about 45 minutes. Nothing here costs money until the first
`apply`.

Spacelift's built-in Azure integration is used instead of a hand-made service
principal. Spacelift creates the app registration in your tenant and rotates its
secret for you, so there is no secret to copy or expire. Spacelift's pricing page
lists this credential-less cloud integration on the Free plan.

## Before you start

You need:

- Owner on the Azure subscription (to grant roles), and permission to grant admin
  consent in Entra ID (Global Administrator or Privileged Role Administrator).
- A Spacelift account on the Free plan, signed in with GitHub.
- The Azure CLI, or the Azure portal.

Write down these two values as you go:

| Value | Where to find it |
|---|---|
| Tenant ID | Azure portal > Microsoft Entra ID > Overview |
| Subscription ID | Azure portal > Subscriptions |

## 1. Create the SQL admin group in Entra ID

OpenTofu makes this group the Azure SQL administrator, so it must exist first.

1. Azure portal > Microsoft Entra ID > Groups > New group.
2. Type **Security**, name `sg-penzy-sql-admins`.
3. Add yourself as a member, then Create.
4. Open the group and copy its **Object ID**.

CLI version:

```bash
az ad group create --display-name sg-penzy-sql-admins --mail-nickname sg-penzy-sql-admins
az ad group member add --group sg-penzy-sql-admins --member-id $(az ad signed-in-user show --query id -o tsv)
az ad group show --group sg-penzy-sql-admins --query id -o tsv
```

## 2. Register the resource providers

A fresh subscription may not have these yet, and the first apply fails with a 409
if they are missing.

```bash
for p in Microsoft.App Microsoft.Web Microsoft.Sql Microsoft.KeyVault \
         Microsoft.ContainerRegistry Microsoft.OperationalInsights \
         Microsoft.ManagedIdentity Microsoft.Insights Microsoft.Consumption; do
  az provider register --namespace $p
done
```

## 3. Connect Spacelift to GitHub

1. In Spacelift, go to Integrate Services and choose GitHub.
2. Install the Spacelift GitHub App on your account.
3. Give it access to **only** the `samirgonz/penzy` repository.

## 4. Create the Azure integration in Spacelift (the app registration)

1. Spacelift > Integrate Services > Discover all integrations > Azure > **Set up
   integration**.
2. Fill in:
   - **Name:** `penzy-azure`
   - **Space:** `root` (or the space you will put the stack in)
   - **Tenant ID:** from the table above
   - **Default subscription ID:** your subscription ID
3. Click **Set up**.
4. On the integration page click **Consent**, sign in to Azure, and click
   **Accept**. If it errors, wait a few minutes and try again; new apps take time to
   replicate in Entra ID.

Spacelift has now created an Enterprise Application in your tenant. You can see it
under Microsoft Entra ID > Enterprise applications.

## 5. Give the Spacelift app its Azure roles

OpenTofu creates resources **and** role assignments (the API's managed identity
gets AcrPull and Key Vault access), so the app needs two roles on the subscription:

| Role | Why |
|---|---|
| Contributor | Create and change the Azure resources |
| Role Based Access Control Administrator | Create the role assignments in `main.tf` |

Portal:

1. Subscriptions > your subscription > Access control (IAM) > Add > Add role
   assignment.
2. Role **Contributor**, assign to **User, group, or service principal**, select the
   Spacelift enterprise application, Review + assign.
3. Repeat for **Role Based Access Control Administrator**. If you want it tighter,
   add the condition that it may only assign AcrPull, Key Vault Secrets User and Key
   Vault Administrator.

(User Access Administrator also works, but it can grant any role, so the RBAC
Administrator role with a condition is safer.)

## 6. Create the stack

1. Spacelift > Stacks > Create stack.
2. **Details:** name `penzy-dev`, space `root`.
3. **Connect to source code:** GitHub, repository `samirgonz/penzy`, branch `main`,
   **project root** `infra`.
4. **Choose vendor:** **OpenTofu**, latest version (1.11 or newer). Not Terraform:
   Spacelift only offers Terraform up to 1.5.7, and the Azure Verified Modules need
   1.11+. Leave **Manage state** on. There is no backend block, so Spacelift keeps
   and locks the state.
5. **Behavior:** leave **Autodeploy off**, so every change waits for your approval.
6. Create the stack.

## 7. Attach the Azure integration to the stack

1. Open the stack > Settings > Integrations > Attach cloud integration.
2. Choose `penzy-azure`, tick **Read** and **Write**, and pick your subscription.
3. Spacelift now injects the `ARM_*` credentials into every run. Do not add
   `ARM_CLIENT_SECRET` yourself.

## 8. Add the OpenTofu variables

Stack > Environment > Edit, and add:

| Name | Value |
|---|---|
| `TF_VAR_sql_admin_group_name` | `sg-penzy-sql-admins` |
| `TF_VAR_sql_admin_object_id` | the group's Object ID from step 1 |
| `TF_VAR_budget_emails` | `["your-email@example.com"]` |

The rest have defaults (`project = penzy`, `environment = dev`,
`location = canadacentral`, `budget_amount = 20`). Add these later, after the
Entra External ID tenant and the API image exist: `TF_VAR_auth_issuer`,
`TF_VAR_auth_audience`, `TF_VAR_api_image`, `TF_VAR_api_port`.

## 9. First plan

1. Stack > **Trigger**. Spacelift runs `tofu plan`.
2. Read the plan. Expect the resource group, identity, registry, Key Vault, SQL
   server and database, Log Analytics, Container Apps environment and app, Static
   Web App, budget and three role assignments, plus a few helper resources inside
   the modules.
3. Two things may fail on the first plan, both explained in the README: the
   free-offer SQL database API version, and the per-subscription free-database
   limit.
4. If the plan looks right, click **Confirm** to apply.

After the apply, follow "After the first apply" in the README: run the SQL scripts,
store the Static Web Apps token in GitHub, and push the API image.

## Sources

- [Spacelift pricing](https://spacelift.io/pricing)
- [Integrate Spacelift with Microsoft Azure](https://docs.spacelift.io/getting-started/integrate-cloud/Azure)
- [Spacelift Azure cloud provider docs](https://docs.spacelift.io/integrations/cloud-providers/azure)
