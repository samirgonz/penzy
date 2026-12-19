# Penzy API

ASP.NET Core minimal API on .NET 10 (LTS, supported to November 2028), implementing
[openapi.yaml](openapi.yaml) against the schema in [../db/schema.sql](../db/schema.sql).

| Path | What it is |
|---|---|
| `src/Penzy.Api/Program.cs` | Hosting: sign-in, CORS, error responses |
| `src/Penzy.Api/Endpoints.cs` | The 23 operations in `openapi.yaml`, each calling `PenzyService` |
| `src/Penzy.Api/PenzyService.cs` | Every rule: points, streaks, urges, levels, circle privacy |
| `src/Penzy.Api/Domain/` | Pure logic: point and streak rules, the urge parser, invite codes |
| `src/Penzy.Api/Data/` | `IPenzyStore` and its Azure SQL version (Dapper) |
| `tests/Penzy.Api.Tests/` | Rule, service and HTTP tests on an in-memory store |
| `Dockerfile` | Non-root, chiseled image on port 8080 |

## Settings

The container app sets all of these (`infra/container-app-api.tf`).

| Variable | Use |
|---|---|
| `AUTH_ISSUER`, `AUTH_AUDIENCE` | Entra External ID issuer and the API's audience. Without both, every call but `/health` gets 401 |
| `SQL_SERVER`, `SQL_DATABASE` | Database to use, signed in with an Entra token |
| `AZURE_CLIENT_ID` | The user-assigned identity to sign in to SQL as. Unset on a developer machine, where the `az login` account is used |
| `CORS_ORIGIN` | The web app's origin, the only one allowed to call the API from a browser |
| `ConnectionStrings__Penzy` | Optional full connection string instead of the SQL settings, e.g. for a local SQL container |

## Behaviour worth knowing

- **Who the caller is** comes only from the token: the `oid` claim (or `sub`), and
  `name` for the display name on first sign-in. The first call creates the user, with
  level 1 active.
- **"Today"** is the user's day in their IANA time zone (default `America/Vancouver`).
- **Streaks** count days with a check-in. One missed day per calendar month is covered
  by the free freeze; the next check-in records it. Multiplier 1.5 from 7 days, 2 from
  30, on check-in, clean day and goal-first only.
- **Awards are idempotent**: the database's unique indexes allow one per kind per day
  (and one per skipped urge), and a repeat returns the first award with
  `awarded: false`.
- **Buying an urge** makes today not clean and takes back today's clean-day points.
- **Level 1's target** is $1,000 until the user sets one (`LevelRules.DefaultTargetCents`);
  the other levels start with none.
- **A level completes** as soon as its money target is met (`moneyDone`, or progress
  reaching the target), in any order, so several can complete at once. The lowest level
  not done is active; the rest are upcoming. The first completion awards its points.
- **A level reopens** when its target stops being met through `PUT` (moneyDone false
  or progress below target). Only that level reopens; a `level_reopened` event takes
  its completion points back, and they never pay again (`payout` goes `none` → `paid`
  → `clawed`).
- **Going back** (`POST /roadmap/levels/{level}/reopen`, optional `progressCents` =
  what's left, 0 by default, below the target) reopens that level and every finished
  level after it (amounts kept). One `level_reopened` event takes back the points they
  hold, and their `payout` goes back to `none`, so finishing them again pays again. A
  `clawed` level stays `clawed`.
- Levels and points change in one transaction. Reopens stay out of the circle feed.
  The streak never gates a level.
- **`/urges/parse`** is plain rules, no AI: numbers, `$`, `k`, `grand` and spoken
  numbers ("two thousand dollars"). The app shows the result for the user to fix.
- **Privacy:** money fields never appear in circle responses, and `level_reopened`
  events never appear in the circle feed. Someone who doesn't share
  with you gets the same 404 as someone who doesn't exist.
- **Errors** always have the `Error` shape. A paused database answers 503
  `database_waking_up` with `Retry-After: 30`.
- **`/health`** doesn't touch the database, so probes don't keep it awake.

## Build and test

```sh
cd api
dotnet test Penzy.Api.slnx
docker build -t penzy-api .
```

To run it locally against the dev database, sign in with `az login` as a member of the
SQL admin group, allow your IP in the server's firewall, then:

```sh
SQL_SERVER=<sql_server_fqdn output> SQL_DATABASE=sqldb-penzy-dev \
AUTH_ISSUER=<issuer> AUTH_AUDIENCE=<audience> dotnet run --project src/Penzy.Api
```
