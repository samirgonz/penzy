import { useState, type FormEvent } from "react";
import { errorText, useApp, useLoad } from "../app-context";
import { ErrorCard, Loading } from "../App";
import { centsToInput, formatCents, parseDollars } from "../format";
import type { Level } from "../types";
import { RoadView } from "./RoadView";

export function RoadmapPage() {
  const { api } = useApp();
  const roadmap = useLoad(() => api.roadmap(), [api]);
  const [chosen, setChosen] = useState<number | null>(null);

  if (!roadmap.data) return roadmap.error ? <ErrorCard error={roadmap.error} retry={roadmap.reload} /> : <Loading />;

  const levels = roadmap.data;
  const current = levels.find((l) => l.status === "active") ?? levels[levels.length - 1];
  const selected = levels.find((l) => l.level === chosen) ?? current;

  return (
    <>
      <h1 className="page-title">Roadmap</h1>
      <p className="muted intro">
        Seven levels, one at a time. A level is done as soon as you've saved its target, and the next one starts.
        Amounts here are private: friends only see your level.
      </p>

      <RoadView levels={levels} selected={selected.level} onSelect={setChosen} />

      <section className={`card level-detail ${selected.status}`} aria-live="polite">
        <p className="level-kicker">
          Level {selected.level} · {selected.status === "done" ? "Done" : selected.status === "active" ? "Current level" : "Locked"}
        </p>
        <h2>{selected.name}</h2>
        <p className="muted small">
          {selected.status === "done" && selected.completedAt
            ? `Finished ${new Date(selected.completedAt).toLocaleDateString()} · +${selected.completionPoints.toLocaleString()} points`
            : `${selected.completionPoints.toLocaleString()} points when done`}
        </p>
        {selected.status === "active" && (
          <ActiveLevel
            key={selected.level}
            level={selected}
            onSaved={() => {
              setChosen(null);
              roadmap.reload();
            }}
          />
        )}
        {selected.status === "locked" && <p>Unlocks when you finish level {selected.level - 1}.</p>}
        {selected.status === "done" && (
          <GoBack
            key={selected.level}
            level={selected}
            levels={levels}
            onDone={() => {
              setChosen(null);
              roadmap.reload();
            }}
          />
        )}
      </section>
    </>
  );
}

/**
 * Going back to a finished level, e.g. after spending the emergency fund on an emergency.
 * Costs the completion points of this level and every finished level after it.
 */
function GoBack({ level, levels, onDone }: { level: Level; levels: Level[]; onDone: () => void }) {
  const { api, notify, pointsChanged } = useApp();
  const [asking, setAsking] = useState(false);
  const [busy, setBusy] = useState(false);
  const [left, setLeft] = useState("0");
  const leftCents = parseDollars(left);
  const leftTooMuch = leftCents != null && level.targetCents != null && level.targetCents > 0 && leftCents >= level.targetCents;
  const leftValid = leftCents !== undefined && !leftTooMuch;

  const undone = levels.filter((l) => l.level >= level.level && l.status === "done");
  const pointsLost = undone.reduce((sum, l) => sum + l.completionPoints, 0);
  const lastUndone = undone[undone.length - 1]?.level ?? level.level;
  const which = lastUndone === level.level ? `level ${level.level}` : `levels ${level.level} to ${lastUndone}`;

  async function goBack() {
    setBusy(true);
    try {
      const result = await api.reopenLevel(level.level, leftCents ?? 0);
      notify(`Back to level ${level.level}. −${result.pointsLost.toLocaleString()} points.`);
      pointsChanged();
      onDone();
    } catch (error) {
      notify(errorText(error), "bad");
      setBusy(false);
    }
  }

  if (!asking) {
    return (
      <div className="go-back">
        <p className="muted small">Had to use this money? That's what it's for. You can go back to this level and build it up again.</p>
        <button className="secondary" onClick={() => setAsking(true)}>
          Go back to this level
        </button>
      </div>
    );
  }

  return (
    <div className="go-back confirm" role="alertdialog" aria-labelledby={`go-back-${level.level}`}>
      <p id={`go-back-${level.level}`}>
        <strong>Go back to level {level.level}?</strong>
      </p>
      <ul className="small">
        <li>
          You'll lose <strong>{pointsLost.toLocaleString()} points</strong>, the points for {which}. Finishing again earns them back.
        </li>
        <li>Level {level.level} becomes your current level{levels.some((l) => l.level > level.level && l.status !== "locked") ? " and the levels after it lock again" : ""}. Your saved amounts are kept.</li>
        <li>Your circle won't see this in their feed, only your new level and points.</li>
      </ul>
      <label className="field">
        <span>How much is left in it now?</span>
        <input value={left} onChange={(e) => setLeft(e.target.value)} inputMode="decimal" placeholder="$0" aria-invalid={!leftValid} />
      </label>
      {leftCents === undefined && <p className="field-error">Enter an amount like 400 or 250.50.</p>}
      {leftTooMuch && <p className="field-error">That's the whole target ({formatCents(level.targetCents ?? 0)}), so the level would still be done.</p>}
      <div className="actions">
        <button className="danger" disabled={busy || !leftValid} onClick={goBack}>
          {busy ? "Going back…" : `Go back and lose ${pointsLost.toLocaleString()} points`}
        </button>
        <button className="secondary" disabled={busy} onClick={() => setAsking(false)}>
          Cancel
        </button>
      </div>
    </div>
  );
}

function ActiveLevel({ level, onSaved }: { level: Level; onSaved: () => void }) {
  const { api, notify, pointsChanged } = useApp();
  const [target, setTarget] = useState(centsToInput(level.targetCents));
  const [progress, setProgress] = useState(centsToInput(level.progressCents));
  const [saving, setSaving] = useState(false);

  const targetCents = parseDollars(target);
  const progressCents = parseDollars(progress);
  const valid = targetCents !== undefined && progressCents !== undefined;
  const percent =
    level.targetCents && level.targetCents > 0 ? Math.min(100, Math.round(((level.progressCents ?? 0) / level.targetCents) * 100)) : 0;

  async function save(changes: { targetCents?: number; progressCents?: number; moneyDone?: boolean }) {
    setSaving(true);
    try {
      const saved = await api.updateLevel(level.level, changes);
      if (saved.status === "done") {
        notify(`Level ${level.level} done! +${saved.completionPoints.toLocaleString()} points`);
        pointsChanged();
      } else {
        notify("Saved.");
      }
      onSaved();
    } catch (error) {
      notify(errorText(error), "bad");
    } finally {
      setSaving(false);
    }
  }

  function submit(e: FormEvent) {
    e.preventDefault();
    if (!valid) return;
    save({
      ...(targetCents !== null ? { targetCents } : {}),
      ...(progressCents !== null ? { progressCents } : {}),
    });
  }

  return (
    <div className="active-level">
      {level.targetCents !== null && (
        <div className="progress" aria-label={`${percent}% of target`}>
          <div className="progress-bar" style={{ width: `${percent}%` }} />
          <span className="progress-text">
            {formatCents(level.progressCents ?? 0)} of {formatCents(level.targetCents)}
          </span>
        </div>
      )}
      <form className="fields" onSubmit={submit}>
        <label className="field">
          <span>Target</span>
          <input value={target} onChange={(e) => setTarget(e.target.value)} inputMode="decimal" placeholder="$1,000" aria-invalid={targetCents === undefined} />
        </label>
        <label className="field">
          <span>Saved so far</span>
          <input value={progress} onChange={(e) => setProgress(e.target.value)} inputMode="decimal" placeholder="$0" aria-invalid={progressCents === undefined} />
        </label>
        <button className="secondary" disabled={!valid || saving}>
          Save
        </button>
      </form>
      {!valid && <p className="field-error">Enter amounts like 1000 or 250.50.</p>}

      <div className="finish-level">
        <p className="muted small">No fixed amount for this level, or it's done another way?</p>
        <button className="secondary" disabled={saving} onClick={() => save({ moneyDone: true })}>
          Mark this level done
        </button>
      </div>
    </div>
  );
}
