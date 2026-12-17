import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { MsalProvider } from "@azure/msal-react";
import { msal, startAuth } from "./auth";
import { App } from "./App";
import "./styles.css";

async function start() {
  const root = createRoot(document.getElementById("root")!);
  let signInError: string | null = null;
  try {
    await startAuth();
  } catch (error) {
    console.error(error);
    signInError = error instanceof Error ? error.message : String(error);
  }
  root.render(
    <StrictMode>
      <MsalProvider instance={msal}>
        <App signInError={signInError} />
      </MsalProvider>
    </StrictMode>,
  );
}

void start();
