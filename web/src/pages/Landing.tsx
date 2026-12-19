import { useState } from "react";
import { Link } from "../router";

// What signed-out visitors see: the landing page, which explains Penzy, and the sign-in
// page it links to. Neither imports the sign-in code, so tests can render them alone.

export function LandingPage() {
  return (
    <div className="landing">
      <section className="hero-screen">
        <RoadToFreedom />
        <header className="landing-nav">
          <Brand />
          <Link to="/signin" className="button primary">
            Sign in
          </Link>
        </header>
        <div className="hero">
          <h1>
            Control your money.
            <br />
            Don't let money control you.
          </h1>
          <p className="hero-lede">
            Penzy turns small daily habits into real progress on your money goals, with a few friends cheering you on
            and a coach that never scolds.
          </p>
          <Link to="/signin" className="button primary large">
            Start your journey
          </Link>
          <p className="small">Free. No bank connection. Your amounts stay private.</p>
        </div>
      </section>

      <main>
        <section className="landing-section">
          <h2>Why Penzy</h2>
          <p className="section-lede">
            Most of us know what we should do with money. The hard part is doing it every day. Penzy rewards what you do,
            not how much you have.
          </p>
          <div className="feature-grid">
            <Feature title="Habits, not spreadsheets">
              One tap a day is enough. No budget sessions and no bank link, just small wins that add up.
            </Feature>
            <Feature title="Points for effort">
              Points come from actions, never amounts, so saving $10 counts as much as saving $1,000.
            </Feature>
            <Feature title="Friends who keep you going">
              A small private circle sees your points, level and streak. A little friendly competition goes a long way.
            </Feature>
          </div>
        </section>

        <section className="landing-section alt">
          <h2>Seven levels, one road</h2>
          <p className="section-lede">
            A clear path from your first $1,000 to building wealth and giving back. Finish a level and you earn its
            points, doubling every step of the way.
          </p>
          <ol className="level-steps">
            {LEVELS.map((name, i) => (
              <li key={name}>
                <span className="level-number">{i + 1}</span>
                <span className="level-name">{name}</span>
                <span className="level-points">{(500 * 2 ** i).toLocaleString()} pts</span>
              </li>
            ))}
          </ol>
        </section>

        <section className="landing-section">
          <h2>Three small daily habits</h2>
          <div className="feature-grid">
            <Feature title="Pause before you buy">
              Say what you want to buy and Penzy starts a 24-hour timer. Skip it and earn a bonus.
            </Feature>
            <Feature title="Check in each evening">
              One tap: "I wrote down today's spending." That's it. Every day builds your streak.
            </Feature>
            <Feature title="Pay your goal first">
              On payday, move any amount to your goal before you spend. Even $10 counts.
            </Feature>
          </div>
        </section>

        <section className="landing-section alt">
          <div className="privacy">
          <div>
            <h2>Your money stays yours</h2>
            <p>
              Friends see your effort: points, level and streak. They never see dollar amounts, balances, debts or what
              you wanted to buy. We don't sell data or show ads.
            </p>
          </div>
          <blockquote className="cheer">
            <p>"Day 12! Your future self says thanks."</p>
            <footer>A typical note from Penzy</footer>
          </blockquote>
          </div>
        </section>

        <section className="landing-cta">
          <h2>Your future self is cheering for you.</h2>
          <p>Start with one small step today.</p>
          <Link to="/signin" className="button primary large">
            Sign in or create an account
          </Link>
        </section>
      </main>

      <footer className="landing-footer">
        <span>© {new Date().getFullYear()} Penzy</span>
        <span>Penzy is a habit tool, not financial advice.</span>
      </footer>
    </div>
  );
}

const LEVELS = [
  "Save a $1,000 starter fund",
  "Pay off all debt except the house",
  "Build a full emergency fund, 3 to 6 months",
  "Invest 15% for retirement",
  "Save for your children's education",
  "Pay off the home early",
  "Build wealth and give",
];

/** Gentle, positive notes for the sign-in page; one a day, the same all day. */
export const SIGN_IN_MESSAGES = [
  {
    title: "Every day is a fresh start.",
    body: "You don't have to be perfect, just a little better than yesterday. Small steps, taken daily, build the freedom you're working toward.",
  },
  {
    title: "Small steps, big future.",
    body: "Every check-in, every pause before a purchase, every dollar moved to your goal is a vote for the life you want.",
  },
  {
    title: "You're doing better than you think.",
    body: "Showing up is the hardest part, and you're here. Let's take today's small step together.",
  },
  {
    title: "Your future self says thank you.",
    body: "The habits you build today are a gift to the person you'll be tomorrow. Welcome in.",
  },
  {
    title: "Progress, not perfection.",
    body: "A missed day doesn't erase your journey. Every return is a win, and we're glad you're here.",
  },
];

export function messageFor(date: Date) {
  const start = Date.UTC(date.getFullYear(), 0, 0);
  const day = Math.floor((Date.UTC(date.getFullYear(), date.getMonth(), date.getDate()) - start) / 86_400_000);
  return SIGN_IN_MESSAGES[day % SIGN_IN_MESSAGES.length];
}

export function SignInPage(props: {
  onSignIn: () => Promise<void>;
  inviting?: boolean;
  signInError?: string | null;
  today?: Date;
}) {
  const [busy, setBusy] = useState(false);
  const message = messageFor(props.today ?? new Date());
  return (
    <main className="signin">
      <RoadToFreedom decorative />
      <div className="signin-card">
        <Brand />
        <Sunrise />
        <h1>{message.title}</h1>
        <p className="signin-message">{message.body}</p>
        {props.inviting && <p className="note">A friend invited you to their circle. Sign in or create an account to join them.</p>}
        {props.signInError && (
          <div className="card error-card" role="alert">
            <p>Sign-in didn't finish. Try again; if it keeps failing, share this with whoever runs Penzy:</p>
            <p className="small muted">{props.signInError.split(" - Correlation ID")[0].slice(0, 300)}</p>
          </div>
        )}
        <button
          className="primary wide"
          disabled={busy}
          onClick={() => {
            setBusy(true);
            props.onSignIn().catch(() => setBusy(false));
          }}
        >
          {busy ? "Opening sign-in…" : "Sign in or create an account"}
        </button>
        <p className="small muted">Free. No bank connection. Your amounts stay private.</p>
        <Link to="/" className="back-link">
          ← What is Penzy?
        </Link>
      </div>
    </main>
  );
}

function Brand() {
  return (
    <Link to="/" className="brand">
      <span className="logo">
        <img src="/favicon.svg" alt="" width={32} height={32} />
        <span>penzy</span>
      </span>
    </Link>
  );
}

function Feature({ title, children }: { title: string; children: string }) {
  return (
    <div className="feature">
      <h3>{title}</h3>
      <p>{children}</p>
    </div>
  );
}

// ---- illustration: a road winding up through green hills toward a rising sun -------------

const W = 1200;
const H = 440;
const HORIZON = 228;
/** Sky added above the scene, so the drawing can fill a whole window with text over the sky. */
const SKY = 360;

/** The road's centre and half-width at t (0 = front edge, 1 = the horizon). */
function roadAt(t: number) {
  const x = 610 + 220 * t + 170 * (1 - t) * Math.sin(2.3 * Math.PI * t);
  const y = H - (H - HORIZON) * Math.pow(t, 0.8);
  const half = 190 * Math.pow(1 - t, 1.5) + 3;
  return { x, y, half };
}

function roadShapes() {
  const n = 80;
  const left: string[] = [];
  const right: string[] = [];
  const centre: string[] = [];
  for (let i = 0; i <= n; i++) {
    const { x, y, half } = roadAt(i / n);
    left.push(`${(x - half).toFixed(1)},${y.toFixed(1)}`);
    right.unshift(`${(x + half).toFixed(1)},${y.toFixed(1)}`);
    if (i < n) centre.push(`${x.toFixed(1)},${y.toFixed(1)}`);
  }
  // Seven stops spread evenly along the road as drawn, so they never crowd at a bend.
  const samples = Array.from({ length: 401 }, (_, i) => roadAt(i / 400));
  const along = [0];
  for (let i = 1; i < samples.length; i++)
    along.push(along[i - 1] + Math.hypot(samples[i].x - samples[i - 1].x, samples[i].y - samples[i - 1].y));
  const total = along[along.length - 1];
  const stops = [0, 1, 2, 3, 4, 5, 6].map((k) => {
    const want = total * (0.1 + (0.8 * k) / 6);
    const { x, y, half } = samples[along.findIndex((d) => d >= want)];
    return { x, y, r: Math.max(2.5, half * 0.05) };
  });
  return {
    road: `M${left.join(" L")} L${right.join(" L")} Z`,
    centre: `M${centre.join(" L")}`,
    stops,
    end: roadAt(1),
  };
}

const SHAPES = roadShapes();

function RoadToFreedom({ decorative = false }: { decorative?: boolean }) {
  const { road, centre, stops, end } = SHAPES;
  return (
    <svg
      className="scene"
      viewBox={`0 0 ${W} ${H + SKY}`}
      preserveAspectRatio="xMidYMax slice"
      {...(decorative ? { "aria-hidden": true } : { role: "img", "aria-labelledby": "road-title" })}
    >
      {!decorative && <title id="road-title">A road winding up through green hills, past seven stops, toward a rising sun.</title>}
        <defs>
          <linearGradient id="sky" x1="0" y1="0" x2="0" y2="1">
            <stop offset="0" stopColor="#cdeee9" />
            <stop offset="0.7" stopColor="#fdf0cf" />
            <stop offset="1" stopColor="#fde7b0" />
          </linearGradient>
          <radialGradient id="glow">
            <stop offset="0" stopColor="#fcd34d" stopOpacity="0.9" />
            <stop offset="1" stopColor="#fcd34d" stopOpacity="0" />
          </radialGradient>
          <linearGradient id="ground" x1="0" y1="0" x2="0" y2="1">
            <stop offset="0" stopColor="#5fb59f" />
            <stop offset="1" stopColor="#2f8f7b" />
          </linearGradient>
          <linearGradient id="asphalt" x1="0" y1="0" x2="0" y2="1">
            <stop offset="0" stopColor="#8a9a95" />
            <stop offset="1" stopColor="#475651" />
          </linearGradient>
        </defs>

        <rect width={W} height={H + SKY} fill="url(#sky)" />
        <g fill="#ffffff" opacity="0.85">
          <ellipse cx="150" cy="300" rx="80" ry="20" />
          <ellipse cx="205" cy="284" rx="50" ry="22" />
          <ellipse cx="1040" cy="250" rx="90" ry="18" />
          <ellipse cx="1095" cy="236" rx="48" ry="20" />
          <ellipse cx="260" cy="430" rx="70" ry="18" />
          <ellipse cx="310" cy="416" rx="46" ry="20" />
          <ellipse cx="980" cy="470" rx="80" ry="16" />
          <ellipse cx="1030" cy="458" rx="44" ry="18" />
        </g>
        <g transform={`translate(0 ${SKY})`}>

        {/* the sun, a ring like Penzy's logo, rising behind the far hills */}
        <circle cx={end.x} cy={HORIZON - 18} r="170" fill="url(#glow)" />
        <circle cx={end.x} cy={HORIZON - 18} r="62" fill="#fde68a" stroke="#fbbf24" strokeWidth="14" />


        <path d={`M0 ${HORIZON + 6} C 180 170, 360 190, 520 ${HORIZON - 6} S 700 ${HORIZON + 4}, 760 ${HORIZON} L760 ${H} L0 ${H} Z`} fill="#9fd4c4" />
        <path d={`M640 ${HORIZON + 2} C 900 196, 1000 150, ${W} 186 L${W} ${H} L640 ${H} Z`} fill="#86c8b5" />
        <rect y={HORIZON} width={W} height={H - HORIZON} fill="url(#ground)" />

        <path d={`M0 ${H} L0 330 C 120 300, 260 330, 360 ${H} Z`} fill="#3f9f88" />
        <path d={`M${W} ${H} L${W} 320 C 1080 290, 960 330, 900 ${H} Z`} fill="#3f9f88" />

        <path d={road} fill="url(#asphalt)" />
        <path d={centre} fill="none" stroke="#fef3c7" strokeWidth="3" strokeDasharray="14 12" strokeLinecap="round" />

        {stops.map((s, i) => (
          <g key={i}>
            <circle cx={s.x} cy={s.y} r={s.r * 2.2} fill="#ffffff" />
            <circle cx={s.x} cy={s.y} r={s.r * 1.4} fill={i === 0 ? "#f59e0b" : "#0f766e"} />
          </g>
        ))}

        {/* the finish flag where the road meets the sun */}
        <g transform={`translate(${end.x + 4} ${end.y})`}>
          <line x1="0" y1="0" x2="0" y2="-30" stroke="#17201d" strokeWidth="2.5" />
          <path d="M0 -30 L20 -24 L0 -18 Z" fill="#f59e0b" />
        </g>

        <g fill="#2a7d6b">
          <Tree x={150} y={372} s={1.2} />
          <Tree x={235} y={392} s={1.5} />
          <Tree x={1010} y={360} s={1.1} />
          <Tree x={1100} y={388} s={1.6} />
          <Tree x={420} y={262} s={0.55} />
          <Tree x={960} y={258} s={0.5} />
        </g>
        </g>
      </svg>
  );
}

function Tree({ x, y, s }: { x: number; y: number; s: number }) {
  return (
    <g transform={`translate(${x} ${y}) scale(${s})`}>
      <rect x="-3" y="-4" width="6" height="16" fill="#6b4f2a" />
      <circle cx="0" cy="-20" r="20" />
      <circle cx="-12" cy="-10" r="13" />
      <circle cx="12" cy="-10" r="13" />
    </g>
  );
}

function Sunrise() {
  return (
    <svg className="signin-sun" viewBox="0 0 160 80" aria-hidden="true">
      <circle cx="80" cy="78" r="64" fill="#fcd34d" opacity="0.35" />
      <circle cx="80" cy="78" r="38" fill="#fde68a" stroke="#fbbf24" strokeWidth="9" />
      <line x1="0" y1="78.5" x2="160" y2="78.5" stroke="#0f766e" strokeWidth="3" />
      <g stroke="#fbbf24" strokeWidth="5" strokeLinecap="round">
        <line x1="80" y1="6" x2="80" y2="20" />
        <line x1="30" y1="26" x2="39" y2="36" />
        <line x1="130" y1="26" x2="121" y2="36" />
        <line x1="8" y1="64" x2="22" y2="66" />
        <line x1="152" y1="64" x2="138" y2="66" />
      </g>
    </svg>
  );
}
