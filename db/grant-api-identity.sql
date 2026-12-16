/* Run once, after terraform apply, connected to the Penzy database as a member
   of the SQL admin group (Entra auth). Terraform can't run T-SQL, so this step
   is manual or a pipeline step.

   Replace id-penzy-dev-api with the "api_identity_name" Terraform output. */

CREATE USER [id-penzy-dev-api] FROM EXTERNAL PROVIDER;
ALTER ROLE db_datareader ADD MEMBER [id-penzy-dev-api];
ALTER ROLE db_datawriter ADD MEMBER [id-penzy-dev-api];
GRANT EXECUTE TO [id-penzy-dev-api];
-- No db_owner, no DDL rights: schema changes go through migrations run by the admin group.
