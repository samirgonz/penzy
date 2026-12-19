# Penzy MVP: architecture and infrastructure

The cheapest secure setup that still has a proper shape: a front end, an API defined
by an OpenAPI spec that everything goes through, and a database behind it. All on
Azure PaaS, no VNet yet, written as infrastructure code and run with OpenTofu by Spacelift.

![Architecture](docs/Penzy%20architecture.png)

## What's in this folder

| Path | What it is |
|---|---|
| `infra/` | OpenTofu code for every Azure resource, one file each, built on Azure Verified Modules |
| `api/openapi.yaml` | The API contract (OpenAPI 3.1, 19 paths) |
| `api/src/Penzy.Api/` | The API: ASP.NET Core minimal API on .NET 10 (see [api/README.md](api/README.md)) |
| `api/tests/` | Unit and HTTP tests (in-memory store, signed test tokens) |
| `api/Dockerfile` | Non-root image on port 8080 |
| `.github/workflows/api.yml` | Tests every change to `api/`; on `main` also pushes the image to the registry |
| `web/` | The front end: React, Vite and TypeScript, signing in with Entra External ID (see [web/README.md](web/README.md)) |
| `.github/workflows/web.yml` | Tests and builds every change to `web/`; on `main` also deploys it to the Static Web App |
| `db/schema.sql` | Azure SQL tables, indexes and level seed data |
| `db/migrations/` | Changes for a database created from an older `schema.sql`, run once in order |
| `db/grant-api-identity.sql` | One-off script giving the API's managed identity database access |
| `docs/` | The architecture diagram and its Mermaid source |

## The pieces and what they cost

| Piece | Choice | Rough monthly cost |
|---|---|---|
| Front end | Static Web Apps, Free tier | $0 |
| API | Container Apps, Consumption plan, 0 to 2 replicas | $0 while idle; the monthly free grant covers light use |
| Database | Azure SQL serverless with the free offer, pauses when the allowance runs out | $0 |
| Sign-in | Entra External ID | $0 up to 50,000 monthly active users |
| Images | Container Registry, Basic | about $5 |
| Secrets | Key Vault, Standard | cents |
| Logs | Log Analytics, capped at 0.5 GB a day | $0 to a few dollars |
| OpenTofu runs | Spacelift Free (2 users) | $0 |

So expect about $5 to $10 a month until real users arrive. A $20 budget alert on the
resource group emails you at 50% spent and at 100% forecast. Check the Azure pricing
pages before relying on these numbers; free grants change.

To save the $5, push images to GitHub Container Registry instead of ACR and give the
container app a registry username and token (stored as a Container Apps secret).

## Security in the MVP

- **No passwords in the system.** Azure SQL uses Entra-only authentication. The API
  signs in with its user-assigned managed identity, which also pulls images and
  reads Key Vault.
- **Least privilege.** The API identity gets read and write on data only, no schema
  rights. Schema changes run as the SQL admin group.
- **Every request is authenticated.** The API validates the Entra External ID token
  (issuer and audience come from `AUTH_ISSUER` and `AUTH_AUDIENCE`) and always takes
  the user from the token, never from the request body.
- **Money stays private.** Level progress, urge prices and transcripts are only
  returned to their owner. Circle endpoints return points, level and streak only,
  and asking for someone who doesn't share with you returns 404, the same as a
  person who doesn't exist.
- **CORS** allows only the Static Web App's address (`CORS_ORIGIN`).

**The trade-off:** without a VNet, the SQL firewall has to allow Azure services,
because Consumption Container Apps have no fixed outbound IP. That opens the
network path to any Azure-hosted caller, but each one still needs an Entra token
for an identity that has a database user, and only the API identity and the admin
group have one.

### When people start paying

1. Move the Container Apps environment into a VNet (workload profiles).
2. Add a private endpoint for Azure SQL and turn off public network access.
3. Add private endpoints for Key Vault and the registry (the registry needs Premium).
4. Put Front Door with WAF in front of the API, or move the front end to Static Web
   Apps Standard and link the API as its backend.
5. Turn on SQL auditing. (Key Vault purge protection is already on in UAT and prod;
   see below.)

### Key Vault purge protection

Purge protection is on in every environment except dev (`local.key_vault_purge_protection`
in `infra/locals.tf`), and `environment` must be `dev`, `uat` or `prod`. The Azure landing
zone policy denies Key Vaults without purge protection; the dev subscription has a policy
exemption for it, set up in the SamirSystemALZ repo (`landing-zones/online/penzy`). Once a
vault has purge protection it can't be turned off, and a deleted vault's name stays taken
for the soft-delete period (7 days here).

## Points rules the API enforces

| Action | Points |
|---|---|
| Daily check-in: "I wrote down today's spending" | 10 |
| Clean day: no unplanned purchase | 10 |
| Log an urge, then skip it after the 24-hour wait | 25 bonus |
| Pay your goal first (any amount, or "nothing this time") | 50 |
| Finish a level | 500, doubling to 32,000 at level 7 (paid once per level) |
| A finished level's money stops being met | Minus that level's completion points |

Daily points multiply by 1.5 from a 7-day streak and by 2 from a 30-day streak (the
maximum). A missed day resets the streak, except for one free freeze a month. The
streak only drives this multiplier; it doesn't hold levels back.

A level completes as soon as its money target is met ($1,000 for level 1 unless you
set another), so someone who already has
$1,000 saved and no debt clears levels 1 and 2 on day one. If a level's target later
stops being met, the level reopens and its completion points come off. Each level pays
its completion points only once, so completing it again after that earns nothing more,
which stops anyone moving money in and out to farm points.

Going back ("Go back to this level") is a separate choice, for when a level's money
gets used, such as the emergency fund after an emergency. You say how much is left in
it (below the target). That level and every finished level after it reopen (their
amounts are kept), and their completion points come off. Unlike a target falling
below, finishing them again after going back earns those points again (except a level
whose points were already taken back once). Friends see the new level and points, but
going back never appears in their feed.

## Setting it up

### 1. Before the first OpenTofu run

1. Create an Entra ID security group for SQL admins and note its name and object ID.
2. Create the Spacelift Azure integration (Spacelift makes the app registration and
   rotates its secret), then give it **Contributor** and **Role Based Access Control
   Administrator** on the subscription. Full steps:
   [docs/setup-azure-and-spacelift.md](docs/setup-azure-and-spacelift.md).
3. Create the Entra External ID tenant in the portal (OpenTofu can't create the
   tenant). Register two apps in it: **Penzy API** (expose a scope such as
   `api://penzy-api/access`) and **Penzy web** (single-page app, redirect URI is the
   Static Web App address, which you get after the first apply).

### 2. Spacelift stack

- **Repository:** your Penzy repo, **branch** `main`, **project root** `infra`.
- **Workflow:** OpenTofu, 1.11 or newer. The Azure Verified Modules need 1.11+, and
  Spacelift only offers Terraform up to 1.5.7. No backend block is needed; leave
  "Manage state" on so Spacelift keeps the state.
- **Azure credentials:** attach the Spacelift Azure integration (read and write);
  it injects the `ARM_*` variables.
- **Environment variables:**
  - `TF_VAR_sql_admin_group_name`, `TF_VAR_sql_admin_object_id`
  - `TF_VAR_budget_emails` = `["you@example.com"]`
  - later: `TF_VAR_auth_issuer`, `TF_VAR_auth_audience`, `TF_VAR_api_image`, `TF_VAR_api_port`
- Leave **autodeploy** off at first, so every plan waits for your approval.

Spacelift's pricing page lists credential-less cloud integrations on the Free plan,
so no long-lived secret has to be stored in the stack.

### 3. After the first apply

1. Connect to the database as a member of the admin group (Azure Data Studio or
   `sqlcmd -G`), run `db/schema.sql`, then `db/grant-api-identity.sql` with the
   `api_identity_name` output filled in. A database created from an older
   `schema.sql` instead needs each script in `db/migrations/` it hasn't had yet, run
   before deploying the API image that needs it.
2. Add `SWA_RESOURCE_ID` (the `static_web_app_id` output) to the GitHub environment
   **dev** (step 3 creates it). The web workflow uses it to fetch the deployment token
   at deploy time, so the token is never stored.
3. In GitHub, create the environment **dev** with the variables `AZURE_CLIENT_ID`
   (the `github_client_id` output), `AZURE_TENANT_ID` (`tenant_id`) and
   `ACR_LOGIN_SERVER` (`acr_login_server`). The next push to `main` that touches
   `api/` (or running the **api** workflow by hand) pushes
   `<acr_login_server>/penzy-api:<commit sha>`; the run summary shows it. Set
   `TF_VAR_api_image` to it and `TF_VAR_api_port = 8080` in Spacelift and apply again.
4. Set `TF_VAR_auth_issuer` and `TF_VAR_auth_audience` from the External ID tenant
   and apply again.

## How `infra/` is laid out

Each Azure resource has its own file, and each one uses its
[Azure Verified Module](https://azure.github.io/Azure-Verified-Modules/) where one exists.
Role assignments are passed to the module of the resource they grant access to.

| File | What it creates | Module |
|---|---|---|
| `versions.tf` | OpenTofu and provider versions | |
| `providers.tf` | azurerm and azapi provider settings | |
| `variables.tf`, `outputs.tf`, `locals.tf`, `data.tf` | Inputs, outputs, naming, current client | |
| `resource-group.tf` | Resource group | `avm-res-resources-resourcegroup` 0.5.0 |
| `log-analytics.tf` | Log Analytics workspace | `avm-res-operationalinsights-workspace` 0.5.0 |
| `managed-identity.tf` | The API's user-assigned identity | `avm-res-managedidentity-userassignedidentity` 0.6.0 |
| `container-registry.tf` | Container registry + AcrPull for the API, AcrPush for GitHub | `avm-res-containerregistry-registry` 0.9.0 |
| `github.tf` | Identity the API workflow signs in as (OIDC, environment `dev` only) | `avm-res-managedidentity-userassignedidentity` 0.6.0 |
| `key-vault.tf` | Key Vault + its two role assignments | `avm-res-keyvault-vault` 0.13.2 |
| `sql-server.tf` | Azure SQL server + firewall rule | `avm-res-sql-server` 0.3.0 |
| `sql-database.tf` | Free-offer database | none: plain `azapi_resource` |
| `container-app-environment.tf` | Container Apps environment | `avm-res-app-managedenvironment` 0.6.0 |
| `container-app-api.tf` | The API container app | `avm-res-app-containerapp` 0.10.0 |
| `static-web-app.tf` | Static Web App | `avm-res-web-staticsite` 0.7.0 |
| `budget.tf` | $20 monthly budget alert | none: no AVM module exists |

Two things to know about the module versions:

- **azurerm stays on 4.x.** Several modules still require azurerm below 5.0, and one
  configuration can only use one azurerm version.
- **Log Analytics is pinned to 0.5.0.** Newer versions need Terraform 1.16, which
  OpenTofu's version numbers don't reach yet.

AVM usage telemetry is off (`enable_telemetry = false`).

## Not checked yet

`tofu validate` passes with OpenTofu 1.13.11 and these exact module and provider
versions. No `plan` has run yet, because that needs Azure credentials. Two things to
watch on the first plan:

- The `azapi_resource.sqldb` API version (`2023-08-01-preview`) must accept
  `useFreeLimit`. If Azure rejects it, try a newer version of
  `Microsoft.Sql/servers/databases`.
- A subscription can have only a limited number of free-offer databases. If the
  limit is already used, set `useFreeLimit = false`.

The OpenAPI file passes `openapi-spec-validator`.
