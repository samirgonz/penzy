import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { useIsAuthenticated } from "@azure/msal-react";
import { createApi } from "./api";
import { getToken, signIn } from "./auth";
import { AppContext, errorText, useApp, useLoad, type Tone } from "./app-context";
import { Link, match, usePath } from "./router";
import { TodayPage } from "./pages/Today";
import { UrgesPage } from "./pages/Urges";
import { RoadmapPage } from "./pages/Roadmap";
import { CirclePage } from "./pages/Circle";
import { PersonPage } from "./pages/Person";
import { InvitePage } from "./pages/Invite";
import { SettingsPage } from "./pages/Settings";
import { LandingPage, SignInPage } from "./pages/Landing";

export function App({ signInError = null }: { signInError?: string | null }) {
  return useIsAuthenticated() ? <Shell /> : <Welcome signInError={signInError} />;
}

/** Signed out: the landing page, or the sign-in page it links to (also used for invites). */
function Welcome({ signInError }: { signInError: string | null }) {
  const path = usePath();
  const inviting = match("/invite/:code", path) !== null;
  if (path === "/signin" || inviting || signInError) {
    // From /signin, come back to today; from an invite, back to the invite.
    return <SignInPage inviting={inviting} signInError={signInError} onSignIn={() => signIn(inviting ? path : "/")} />;
  }
  return <LandingPage />;
}

interface Toast {
  id: number;
  text: string;
  tone: Tone;
}

function Shell() {
  const [waking, setWaking] = useState(false);
  const [toast, setToast] = useState<Toast | null>(null);
  const [pointsVersion, setPointsVersion] = useState(0);
  const api = useMemo(() => createApi({ baseUrl: import.meta.env.VITE_API_URL, getToken, onWaking: setWaking }), []);

  const notify = useCallback((text: string, tone: Tone = "good") => setToast({ id: Date.now(), text, tone }), []);
  const pointsChanged = useCallback(() => setPointsVersion((v) => v + 1), []);
  const context = useMemo(() => ({ api, notify, pointsChanged, pointsVersion }), [api, notify, pointsChanged, pointsVersion]);

  useEffect(() => {
    if (!toast) return;
    const timer = setTimeout(() => setToast(null), 3500);
    return () => clearTimeout(timer);
  }, [toast]);

  // The first call creates the user. On a device's first visit, also set the user's
  // time zone to the device's, so "today" matches their day.
  const me = useLoad(async () => {
    const current = await api.me();
    const key = `penzy.timeZoneSet.${current.id}`;
    if (!localStorage.getItem(key)) {
      const deviceZone = Intl.DateTimeFormat().resolvedOptions().timeZone;
      localStorage.setItem(key, "1");
      if (deviceZone && deviceZone !== current.timeZone) return api.updateMe({ timeZone: deviceZone });
    }
    return current;
  }, [api]);

  return (
    <AppContext.Provider value={context}>
      <Sidebar />
      <header className="top">
        <Link to="/" className="brand">
          <Logo />
        </Link>
        <PointsPill />
        <Link to="/settings" className="icon-button" aria-current={usePath() === "/settings" ? "page" : undefined}>
          <span className="visually-hidden">Settings</span>
          <GearIcon />
        </Link>
      </header>
      {waking && (
        <div className="banner" role="status">
          Waking up the database. After a quiet spell this takes up to a minute.
        </div>
      )}
      <main className="page">
        {me.data ? (
          <Pages />
        ) : me.error ? (
          <ErrorCard error={me.error} retry={me.reload} />
        ) : (
          <Loading />
        )}
      </main>
      <Tabs />
      {toast && (
        <div key={toast.id} className={`toast ${toast.tone}`} role="status" aria-live="polite">
          {toast.text}
        </div>
      )}
    </AppContext.Provider>
  );
}

function Pages() {
  const path = usePath();
  let params: Record<string, string> | null;
  if (path === "/" || path === "/signin") return <TodayPage />;
  if (path === "/urges") return <UrgesPage />;
  if (path === "/roadmap") return <RoadmapPage />;
  if (path === "/circle") return <CirclePage />;
  if (path === "/settings") return <SettingsPage />;
  if ((params = match("/circle/:userId", path))) return <PersonPage key={params.userId} userId={params.userId} />;
  if ((params = match("/invite/:code", path))) return <InvitePage key={params.code} code={params.code} />;
  return (
    <section className="card">
      <h1>Not found</h1>
      <p>
        <Link to="/">Go to today</Link>
      </p>
    </section>
  );
}

/** Desktop only: the logo, every section and your streak and points, down the left side. */
function Sidebar() {
  const path = usePath();
  return (
    <aside className="sidebar">
      <Link to="/" className="brand">
        <Logo />
      </Link>
      <nav aria-label="Main">
        {[...tabs, { to: "/settings", label: "Settings", icon: <GearIcon /> }].map((tab) => {
          const active = tab.to === "/" ? path === "/" : path === tab.to || path.startsWith(`${tab.to}/`);
          return (
            <Link key={tab.to} to={tab.to} className="side-link" aria-current={active ? "page" : undefined}>
              {tab.icon}
              <span>{tab.label}</span>
            </Link>
          );
        })}
      </nav>
      <SideStats />
    </aside>
  );
}

function SideStats() {
  const { api, pointsVersion } = useApp();
  const points = useLoad(() => api.points(), [api, pointsVersion]);
  const p = points.data;
  return (
    <div className="side-stats" aria-label="Your points">
      <div>
        <span className="side-stat-value">
          <FlameIcon /> {p ? p.streakDays : "…"}
        </span>
        <span className="side-stat-label">day streak</span>
      </div>
      <div>
        <span className="side-stat-value">{p ? p.thisMonth.toLocaleString() : "…"}</span>
        <span className="side-stat-label">points this month</span>
      </div>
    </div>
  );
}

const tabs = [
  { to: "/", label: "Today", icon: <SunIcon /> },
  { to: "/urges", label: "Urges", icon: <ClockIcon /> },
  { to: "/roadmap", label: "Roadmap", icon: <StepsIcon /> },
  { to: "/circle", label: "Circle", icon: <PeopleIcon /> },
];

function Tabs() {
  const path = usePath();
  return (
    <nav className="tabs" aria-label="Main">
      {tabs.map((tab) => {
        const active = tab.to === "/" ? path === "/" : path === tab.to || path.startsWith(`${tab.to}/`);
        return (
          <Link key={tab.to} to={tab.to} className="tab" aria-current={active ? "page" : undefined}>
            {tab.icon}
            <span>{tab.label}</span>
          </Link>
        );
      })}
    </nav>
  );
}

function PointsPill() {
  const { api, pointsVersion } = useApp();
  const points = useLoad(() => api.points(), [api, pointsVersion]);
  if (!points.data) return <span className="pill muted">…</span>;
  return (
    <Link to="/" className="pill" aria-current={undefined}>
      <span title="Day streak">
        <FlameIcon /> {points.data.streakDays}
      </span>
      <span className="pill-sep" aria-hidden="true" />
      <span title="Points this month">{points.data.thisMonth.toLocaleString()} pts</span>
    </Link>
  );
}

export function Loading({ label = "Loading…" }: { label?: string }) {
  // After a quiet spell the API starts from zero and the database resumes from
  // auto-pause, so a first load can take a minute. Say so instead of just spinning.
  const [slow, setSlow] = useState(false);
  useEffect(() => {
    const timer = setTimeout(() => setSlow(true), 5000);
    return () => clearTimeout(timer);
  }, []);
  return (
    <div className="loading" role="status">
      <span className="spinner" aria-hidden="true" />
      <span>
        {label}
        {slow && <span className="loading-slow">Penzy is waking up after a quiet spell. This can take up to a minute.</span>}
      </span>
    </div>
  );
}

export function ErrorCard({ error, retry }: { error: unknown; retry?: () => void }) {
  return (
    <section className="card error-card" role="alert">
      <p>{errorText(error)}</p>
      {retry && (
        <button className="secondary" onClick={retry}>
          Try again
        </button>
      )}
    </section>
  );
}

export function Logo({ large = false }: { large?: boolean }) {
  return (
    <span className={large ? "logo large" : "logo"}>
      <img src="/favicon.svg" alt="" width={large ? 48 : 28} height={large ? 48 : 28} />
      <span>penzy</span>
    </span>
  );
}

function Svg({ children }: { children: ReactNode }) {
  return (
    <svg viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      {children}
    </svg>
  );
}
function SunIcon() {
  return <Svg><circle cx="12" cy="12" r="4" /><path d="M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4" /></Svg>;
}
function ClockIcon() {
  return <Svg><circle cx="12" cy="12" r="9" /><path d="M12 7v5l3 2" /></Svg>;
}
function StepsIcon() {
  // A winding road with a stop at each turn, like the Roadmap screen.
  return (
    <Svg>
      <path d="M4 4h12a3.5 3.5 0 0 1 0 7H8a3.5 3.5 0 0 0 0 7h12" />
      <circle cx="19.5" cy="7.5" r="1.6" fill="currentColor" stroke="none" />
      <circle cx="4.5" cy="14.5" r="1.6" fill="currentColor" stroke="none" />
      <path d="M20 18v-4l2.5 1-2.5 1" strokeWidth="1.5" />
    </Svg>
  );
}
function PeopleIcon() {
  return <Svg><circle cx="9" cy="8" r="3.5" /><path d="M2.5 20c0-3.6 2.9-6 6.5-6s6.5 2.4 6.5 6" /><path d="M16 4.6a3.5 3.5 0 0 1 0 6.8M18 14.3c2.1.7 3.5 2.8 3.5 5.7" /></Svg>;
}
function GearIcon() {
  return <Svg><circle cx="12" cy="12" r="3" /><path d="M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z" /></Svg>;
}
export function FlameIcon() {
  return (
    <svg viewBox="0 0 24 24" width="14" height="14" fill="currentColor" aria-hidden="true" className="flame">
      <path d="M12 2c1 3.5-1.5 5-1.5 8a2.5 2.5 0 0 0 5 0c0-.8-.2-1.5-.5-2.2C17.6 9.4 19 12 19 14.5A7 7 0 0 1 5 14.5C5 9.5 9.5 7 12 2z" />
    </svg>
  );
}
export function MicIcon() {
  return <Svg><rect x="9" y="3" width="6" height="11" rx="3" /><path d="M5 11a7 7 0 0 0 14 0M12 18v3" /></Svg>;
}
