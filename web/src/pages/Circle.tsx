import { useState } from "react";
import { errorText, useApp, useLoad } from "../app-context";
import { ErrorCard, FlameIcon, Loading } from "../App";
import { feedText, ordinal, relativeTime } from "../format";
import { Link } from "../router";
import type { Invite } from "../types";

export function CirclePage() {
  const { api } = useApp();
  const [period, setPeriod] = useState<"month" | "all">("month");
  const board = useLoad(() => api.leaderboard(period), [api, period]);
  const feed = useLoad(() => api.feed(20), [api]);
  const now = new Date();

  return (
    <>
      <h1 className="page-title">Circle</h1>
      <div className="split">
      <div className="split-main">

      <div className="segmented" role="group" aria-label="Period">
        <button aria-pressed={period === "month"} onClick={() => setPeriod("month")}>
          This month
        </button>
        <button aria-pressed={period === "all"} onClick={() => setPeriod("all")}>
          All time
        </button>
      </div>

      {board.data ? (
        <ol className="card list leaderboard">
          {board.data.map((m) => (
            <li key={m.userId} className={m.isMe ? "list-row me" : "list-row"}>
              <span className="rank" aria-label={`${ordinal(m.rank)} place`}>
                {m.rank}
              </span>
              <span className="who">
                {m.isMe ? (
                  <strong>{m.displayName} (you)</strong>
                ) : (
                  <Link to={`/circle/${m.userId}`}>
                    <strong>{m.displayName}</strong>
                  </Link>
                )}
                <span className="muted small">
                  Level {m.level} · <FlameIcon /> {m.streakDays}
                </span>
              </span>
              <span className="score">{m.points.toLocaleString()}</span>
            </li>
          ))}
        </ol>
      ) : board.error ? (
        <ErrorCard error={board.error} retry={board.reload} />
      ) : (
        <Loading />
      )}
      {board.data?.length === 1 && <p className="muted empty">It's just you so far. Invite a friend to keep each other going.</p>}
      </div>

      <div className="split-side">
      <InviteCard />

      <h2 className="section-title">Activity</h2>
      {feed.data ? (
        feed.data.length === 0 ? (
          <p className="muted empty">When friends check in, skip urges or finish levels, you'll see it here.</p>
        ) : (
          <ul className="card list feed">
            {feed.data.map((f, i) => (
              <li key={`${f.userId}-${f.at}-${i}`} className="list-row">
                <span>
                  <strong>{f.displayName}</strong> {feedText[f.kind]}
                  <span className="muted small"> · {relativeTime(new Date(f.at), now)}</span>
                </span>
                <span className="chip points">+{f.points}</span>
              </li>
            ))}
          </ul>
        )
      ) : feed.error ? (
        <ErrorCard error={feed.error} retry={feed.reload} />
      ) : (
        <Loading />
      )}
      </div>
      </div>
    </>
  );
}

function InviteCard() {
  const { api, notify } = useApp();
  const [invite, setInvite] = useState<Invite | null>(null);
  const [busy, setBusy] = useState(false);
  const link = invite ? `${window.location.origin}/invite/${invite.code}` : "";

  async function create() {
    setBusy(true);
    try {
      setInvite(await api.createInvite());
    } catch (error) {
      notify(errorText(error), "bad");
    } finally {
      setBusy(false);
    }
  }

  async function share() {
    if (navigator.share) {
      try {
        await navigator.share({ title: "Join my Penzy circle", text: "Keep me honest with my money goals on Penzy:", url: link });
        return;
      } catch {
        // cancelled, or not allowed: fall back to copying
      }
    }
    try {
      await navigator.clipboard.writeText(link);
      notify("Link copied.");
    } catch {
      notify("Couldn't copy. Select the link and copy it.", "bad");
    }
  }

  return (
    <section className="card">
      <h2>Invite a friend</h2>
      <p className="muted">
        They'll see your points, level and streak, and you'll see theirs if they share back. Money amounts always stay private.
      </p>
      {invite ? (
        <>
          <input className="invite-link" readOnly value={link} onFocus={(e) => e.target.select()} aria-label="Invite link" />
          <div className="actions">
            <button className="primary" onClick={share}>
              Share link
            </button>
          </div>
          <p className="muted small">
            Works once, until {new Date(invite.expiresAt).toLocaleDateString(undefined, { month: "short", day: "numeric" })}. Code {invite.code}.
          </p>
        </>
      ) : (
        <button className="primary" disabled={busy} onClick={create}>
          {busy ? "Creating…" : "Create invite link"}
        </button>
      )}
    </section>
  );
}
