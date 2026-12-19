import { InteractionRequiredAuthError, PublicClientApplication } from "@azure/msal-browser";

// Sign-in with Entra External ID (the Penzy External tenant), through MSAL with PKCE.
// The access token is for the Penzy API's `access` scope.

const authority = import.meta.env.VITE_AUTHORITY;
export const apiScopes = [import.meta.env.VITE_API_SCOPE];

export const msal = new PublicClientApplication({
  auth: {
    clientId: import.meta.env.VITE_CLIENT_ID,
    authority,
    knownAuthorities: [new URL(authority).host],
    redirectUri: window.location.origin,
    postLogoutRedirectUri: window.location.origin,
  },
  cache: { cacheLocation: "localStorage" },
});

const RETURN_TO = "penzy.returnTo";

/** Starts sign-in (or sign-up), coming back to returnTo (default: the current page) afterwards. */
export function signIn(returnTo = window.location.pathname + window.location.search): Promise<void> {
  sessionStorage.setItem(RETURN_TO, returnTo);
  return msal.loginRedirect({ scopes: apiScopes });
}

export function signOut(): Promise<void> {
  return msal.logoutRedirect({ account: msal.getActiveAccount() ?? undefined });
}

/** Call once at start-up: finishes a sign-in redirect and picks the account to use. */
export async function startAuth(): Promise<void> {
  await msal.initialize();
  const result = await msal.handleRedirectPromise();
  if (result?.account) {
    msal.setActiveAccount(result.account);
    const returnTo = sessionStorage.getItem(RETURN_TO);
    sessionStorage.removeItem(RETURN_TO);
    if (returnTo && returnTo.startsWith("/")) window.history.replaceState(null, "", returnTo);
  } else if (!msal.getActiveAccount()) {
    const [first] = msal.getAllAccounts();
    if (first) msal.setActiveAccount(first);
  }
}

/** An access token for the API, renewed silently; falls back to the sign-in page. */
export async function getToken(): Promise<string> {
  const account = msal.getActiveAccount();
  if (!account) {
    await signIn();
    return new Promise(() => {}); // the page is navigating away
  }
  try {
    return (await msal.acquireTokenSilent({ scopes: apiScopes, account })).accessToken;
  } catch (error) {
    if (error instanceof InteractionRequiredAuthError) {
      sessionStorage.setItem(RETURN_TO, window.location.pathname + window.location.search);
      await msal.acquireTokenRedirect({ scopes: apiScopes, account });
      return new Promise(() => {});
    }
    throw error;
  }
}
