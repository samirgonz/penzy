import { useState } from "react";
import { Link } from "../router";
import journeyPicture from "../assets/penzy-journey.webp";

// What signed-out visitors see: the landing page, which explains Penzy, and the sign-in
// page it links to. Neither imports the sign-in code, so tests can render them alone.

export function LandingPage() {
  return (
    <div className="landing">
      <section className="hero-screen">
        <header className="landing-nav">
          <Brand />
          <Link to="/signin" className="button primary">
            Sign in
          </Link>
        </header>
        <div className="hero">
          <div className="hero-copy">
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
          <JourneyPicture framed />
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
      <JourneyPicture decorative />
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

// ---- illustration: a path with gold coins winding up green hills to a home ---------------

/**
 * The journey picture from the Lovable design: framed beside the words on the landing page,
 * or filling the window behind the sign-in card.
 */
function JourneyPicture({ decorative = false, framed = false }: { decorative?: boolean; framed?: boolean }) {
  return (
    <div className={framed ? "journey-picture" : "scene"}>
      <img
        src={journeyPicture}
        alt={decorative ? "" : "A path with gold coins winding up through green hills to a home under a warm sun."}
        width={1536}
        height={1024}
        decoding="async"
      />
    </div>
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
