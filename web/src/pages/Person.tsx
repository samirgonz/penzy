import { useState } from "react";
import { ApiError } from "../api";
import { errorText, useApp, useLoad } from "../app-context";
import { ErrorCard, FlameIcon, Loading } from "../App";
import { ordinal } from "../format";
import { Link, navigate } from "../router";

export function PersonPage({ userId }: { userId: string }) {
  const { api, notify } = useApp();
  const person = useLoad(() => api.person(userId), [api, userId]);
  const [removing, setRemoving] = useState(false);

  if (!person.data) {
    if (person.error instanceof ApiError && person.error.status === 404) {
      return (
        <section className="card">
          <h1>Not in your circle</h1>
          <p className="muted">This person doesn't share with you, or the link is wrong.</p>
          <Link to="/circle">Back to your circle</Link>
        </section>
      );
    }
    return person.error ? <ErrorCard error={person.error} retry={person.reload} /> : <Loading />;
  }
  const p = person.data;

  async function remove() {
    if (!window.confirm(`Remove ${p.displayName} from your circle? Neither of you will see the other any more.`)) return;
    setRemoving(true);
    try {
      await api.removePerson(p.userId);
      notify(`${p.displayName} removed.`);
      navigate("/circle", true);
    } catch (error) {
      notify(errorText(error), "bad");
      setRemoving(false);
    }
  }

  return (
    <>
      <Link to="/circle" className="back">
        ← Circle
      </Link>
      <div className="split">
      <div className="split-main">
      <section className="card profile">
        <h1>{p.displayName}</h1>
        <p className="muted">
          {ordinal(p.rank)} this month · {p.points.toLocaleString()} points
        </p>
        <div className="stats">
          <div className="stat">
            <span className="stat-value">{p.level}</span>
            <span className="stat-label">level</span>
          </div>
          <div className="stat">
            <span className="stat-value">
              <FlameIcon /> {p.streakDays}
            </span>
            <span className="stat-label">day streak</span>
          </div>
        </div>
        <p>
          Working on: <strong>{p.levelName}</strong>
        </p>
      </section>
      </div>

      <div className="split-side">
      <section className="card">
        <h2>Their circle</h2>
        {p.sharedConnections.length === 0 && p.hiddenConnections === 0 ? (
          <p className="muted">Just you, for now.</p>
        ) : (
          <>
            {p.sharedConnections.length > 0 && (
              <p>
                You both know{" "}
                {p.sharedConnections.map((c, i) => (
                  <span key={c.userId}>
                    {i > 0 && (i === p.sharedConnections.length - 1 ? " and " : ", ")}
                    <Link to={`/circle/${c.userId}`}>{c.displayName}</Link>
                  </span>
                ))}
                .
              </p>
            )}
            {p.hiddenConnections > 0 && (
              <p className="muted">
                {p.hiddenConnections} other {p.hiddenConnections === 1 ? "person" : "people"} you're not connected with.
              </p>
            )}
          </>
        )}
      </section>

      <button className="danger" disabled={removing} onClick={remove}>
        Remove from my circle
      </button>
      </div>
      </div>
    </>
  );
}
