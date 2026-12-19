# Penzy web

The front end: React 19, Vite and TypeScript, served by Azure Static Web Apps (Free).
Sign-in is Entra External ID (the Penzy External tenant) through MSAL with PKCE; every
API call carries an access token for the Penzy API's `access` scope.

| Path | What it is |
|---|---|
| `src/main.tsx`, `src/auth.ts` | Start-up and sign-in (MSAL) |
| `src/api.ts` | Typed client for every operation in `api/openapi.yaml`; retries while the paused database wakes up |
| `src/App.tsx` | The signed-out pages or the app, routes; the app has a header and bottom tabs on phones, and a sidebar on screens 64rem (about 1024 px) and wider, where every page also spreads into two columns |
| `src/pages/` | Today, Urges, Roadmap (with the road in `RoadView.tsx`), Circle, a person, an invite, Settings; and for signed-out visitors, `Landing.tsx`: the landing page at `/` (what Penzy is, with a drawn road illustration) and the sign-in page at `/signin` (a positive message that changes daily, and the sign-in button) |
| `src/road.ts` | The road's geometry: turns, stops and how far along you are |
| `src/speech.ts` | Voice input with the browser's own speech recognition |
| `src/format.ts` | Money and time formatting |
| `public/staticwebapp.config.json` | SPA fallback and security headers (CSP, Permissions-Policy) |
| `.env` | Settings for dev: authority, client ID, API scope and URL. None are secret |

## Run it locally

```sh
cd web
npm ci
npm run dev    # http://localhost:5173
npm test
```

Locally the app calls the dev API through Vite's proxy (`/api`), so the API's CORS rule
(Static Web App origin only) doesn't apply. `http://localhost:5173` and the Static Web
App's address are redirect URIs of the Penzy web app registration, under the
**Single-page application** platform. Under Web or Mobile and desktop, sign-in fails
with `AADSTS9002326`.

## Deploy

`.github/workflows/web.yml` tests and builds every change; on `main` it deploys to the
dev Static Web App. It fetches the deployment token at deploy time with a narrow role,
so no token is stored in GitHub.

## Notes

- **Voice:** Chrome, Edge and Safari have speech recognition built in; elsewhere the
  mic button doesn't show and the user types. The text goes to `/urges/parse`, and the
  user confirms the item and price before saving.
- **Time zone:** on a device's first sign-in, the user's time zone is set to the
  device's, so "today" matches their day. It can be changed in Settings.
- **Roadmap:** the seven levels are stops on a winding road. The green covers every
  finished level, then the share saved of the current level's target on the way to its
  stop: $250 of $1,000 is a quarter of the way. Reaching the target finishes the level
  and starts the next one. Checking **Complete** fills "Saved so far" with the target
  and locks it (unchecking unlocks it and keeps the amount); with no target, it marks
  the level done. Either way the level finishes when you save.
- **Going back a level:** a finished level has "Go back to this level", which first
  shows how many points it costs and asks how much is left. See the points rules in the main README.
- **Privacy:** money amounts appear only on the owner's screens (urges, roadmap).
