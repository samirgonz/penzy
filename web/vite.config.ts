/// <reference types="vitest/config" />
import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

// `npm run dev` serves the app on http://localhost:5173 (a redirect URI of the Penzy web
// app registration) and proxies /api to the dev API. The browser then calls its own
// origin, so the API's CORS rule (Static Web App origin only) doesn't get in the way.
const devApi = "https://ca-penzy-dev-api.ashycoast-598efb8c.canadacentral.azurecontainerapps.io";

export default defineConfig({
  plugins: [react()],
  // MSAL is most of the bundle (about 150 kB gzipped in all); one file is fine here.
  build: { chunkSizeWarningLimit: 700 },
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      "/api": { target: devApi, changeOrigin: true, rewrite: (path) => path.replace(/^\/api/, "") },
    },
  },
  test: { environment: "node" },
});
