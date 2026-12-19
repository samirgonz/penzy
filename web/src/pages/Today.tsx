import { useState } from "react";
import { errorText, useApp, useLoad } from "../app-context";
import { ErrorCard, FlameIcon, Loading } from "../App";
import { formatCents, formatDay, ordinal } from "../format";
import { levelFraction } from "../road";
import { Link } from "../router";
import type { Award } from "../types";

export function awardText(award: Award): string {
  if (!award.awarded) return award.points > 0 ? "Already counted today." : "Noted.";
  const boost = award.multiplier > 1 ? ` (${award.multiplier}× streak bonus)` : "";
  return `+${award.points} points${boost}`;
}

export function TodayPage() {
  const { api, notify, pointsChanged } = useApp();
  const today = useLoad(() => api.today(), [api]);
  const points = useLoad(() => api.points(), [api]);
  const [busy, setBusy] = useState<string | null>(null);

  async function act(key: string, call: () => Promise<Award>, message?: (a: Award) => string) {
    setBusy(key);
    try {
      const award = await call();
      notify(message ? message(award) : awardText(award));
      today.reload();
      points.reload();
      pointsChanged();
    } catch (error) {
      notify(errorText(error), "bad");
    } finally {
      setBusy(null);
    }
  }

  if (!today.data) return today.error ? <ErrorCard error={today.error} retry={today.reload} /> : <Loading />;
  const t = today.data;
  const p = points.data;
  const multiplier = p?.multiplier ?? 1;

  return (
    <>
      <h1 className="page-title">{formatDay(t.day)}</h1>
      <div className="split">
      <div className="split-main">

      <section className="stats" aria-label="Your progress">
        <div className="stat">
          <span className="stat-value">
            <FlameIcon /> {p?.streakDays ?? "–"}
          </span>
          <span className="stat-label">day streak</span>
        </div>
        <div className="stat">
          <span className="stat-value">{multiplier}×</span>
          <span className="stat-label">{multiplier >= 2 ? "max bonus" : multiplier > 1 ? "until 30 days" : "from 7 days: 1.5×"}</span>
        </div>
        <div className="stat">
          <span className="stat-value">{t.pointsToday}</span>
          <span className="stat-label">points today</span>
        </div>
        <div className="stat">
          <span className="stat-value">{p?.freezesLeftThisMonth ?? "–"}</span>
          <span className="stat-label">freeze left</span>
        </div>
      </section>

      <div className="today-grid">
      <section className="card task">
        <div>
          <h2>Daily check-in</h2>
          <p>Did you write down today's spending?</p>
        </div>
        {t.checkedIn ? (
          <p className="done">✓ Checked in</p>
        ) : (
          <button className="primary" disabled={busy !== null} onClick={() => act("checkin", api.checkIn)}>
            I wrote it down · +10
          </button>
        )}
      </section>

      <section className="card task">
        <div>
          <h2>Clean day</h2>
          <p>No unplanned purchases today?</p>
        </div>
        {t.cleanDay === true ? (
          <p className="done">✓ Clean day</p>
        ) : t.cleanDay === false ? (
          <p className="muted">Not today, and that's fine. Tomorrow's a fresh start.</p>
        ) : (
          <div className="actions">
            <button className="primary" disabled={busy !== null} onClick={() => act("clean", () => api.cleanDay(true))}>
              Yes, clean · +10
            </button>
            <button
              className="secondary"
              disabled={busy !== null}
              onClick={() => act("unclean", () => api.cleanDay(false), () => "Noted. Thanks for being honest.")}
            >
              Not today
            </button>
          </div>
        )}
      </section>

      <section className="card task">
        <div>
          <h2>Pay your goal first</h2>
          <p>Before spending, did you move money to your current level's goal?</p>
        </div>
        {t.goalFirst ? (
          <p className="done">✓ {t.goalFirst === "moved" ? "Money moved" : "Checked: nothing this time"}</p>
        ) : (
          <div className="actions">
            <button className="primary" disabled={busy !== null} onClick={() => act("moved", () => api.goalFirst("moved"))}>
              I moved money · +50
            </button>
            <button className="secondary" disabled={busy !== null} onClick={() => act("nothing", () => api.goalFirst("nothing"))}>
              Nothing this time · +50
            </button>
          </div>
        )}
      </section>

      <section className="card">
        <h2>Got an urge to buy something?</h2>
        <p>
          {t.waitingUrges > 0
            ? `${t.waitingUrges} ${t.waitingUrges === 1 ? "urge is" : "urges are"} waiting out the 24 hours.`
            : "Log it and wait 24 hours. Skip it then for 25 bonus points."}
        </p>
        <Link to="/urges" className="button-link">
          {t.waitingUrges > 0 ? "See waiting urges" : "Log an urge"}
        </Link>
      </section>
      </div>
      </div>
      <aside className="split-side">
        <LevelGlance />
        <CircleGlance />
      </aside>
      </div>
    </>
  );
}

/** Beside the tasks: how far along the current level is. */
function LevelGlance() {
  const { api, pointsVersion } = useApp();
  const roadmap = useLoad(() => api.roadmap(), [api, pointsVersion]);
  if (!roadmap.data) return null;
  const level = roadmap.data.find((l) => l.status === "active");
  if (!level) {
    return (
      <section className="card glance">
        <p className="level-kicker">Roadmap</p>
        <h2>All seven levels done</h2>
        <Link to="/roadmap">See your road</Link>
      </section>
    );
  }
  const percent = Math.round(levelFraction(level) * 100);
  return (
    <section className="card glance">
      <p className="level-kicker">Level {level.level} of 7</p>
      <h2>{level.name}</h2>
      {level.targetCents ? (
        <>
          <div className="progress" aria-label={`${percent}% of target`}>
            <div className="progress-bar" style={{ width: `${percent}%` }} />
            <span className="progress-text">{percent}%</span>
          </div>
          <p className="muted small">
            {formatCents(level.progressCents ?? 0)} of {formatCents(level.targetCents)} saved
          </p>
        </>
      ) : (
        <p className="muted small">Set a target to see how far along you are.</p>
      )}
      <Link to="/roadmap">Open the roadmap</Link>
    </section>
  );
}

/** Beside the tasks: the top of the circle this month. */
function CircleGlance() {
  const { api, pointsVersion } = useApp();
  const board = useLoad(() => api.leaderboard("month"), [api, pointsVersion]);
  if (!board.data) return null;
  const me = board.data.find((m) => m.isMe);
  return (
    <section className="card glance">
      <p className="level-kicker">Your circle this month</p>
      {board.data.length <= 1 ? (
        <p className="muted small">It's just you so far. Invite a friend to keep each other going.</p>
      ) : (
        <>
          <h2>{me ? `You're ${ordinal(me.rank)}` : "This month"}</h2>
          <ol className="glance-board">
            {board.data.slice(0, 3).map((m) => (
              <li key={m.userId} className={m.isMe ? "me" : undefined}>
                <span className="rank">{m.rank}</span>
                <span className="who">{m.isMe ? "You" : m.displayName}</span>
                <span className="score">{m.points.toLocaleString()}</span>
              </li>
            ))}
          </ol>
        </>
      )}
      <Link to="/circle">Open your circle</Link>
    </section>
  );
}
