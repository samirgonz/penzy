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
        Seven levels. A level is done as soon as its money is there, so if you already have some of them, mark them done
        today. Amounts here are private: friends only see your level.
      </p>

      <RoadView levels={levels} selected={selected.level} onSelect={setChosen} />

      <section className={`card level-detail ${selected.status}`} aria-live="polite">
        <p className="level-kicker">
          Level {selected.level} · {selected.status === "done" ? "Done" : selected.status === "active" ? "Current level" : "Coming up"}
        </p>
        <h2>{selected.name}</h2>
        <p className="muted small">
          {selected.status === "done" && selected.completedAt
            ? `Finished ${new Date(selected.completedAt).toLocaleDateString()}${selected.payout === "paid" ? ` · +${selected.completionPoints.toLocaleString()} points` : ""}`
            : selected.payout === "clawed"
              ? "Its points were already earned once, so finishing it again earns none."
              : `${selected.completionPoints.toLocaleString()} points when done`}
        </p>
        {selected.status !== "done" && (
          <LevelMoney
            key={selected.level}
            level={selected}
            onSaved={() => {
              setChosen(null);
              roadmap.reload();
            }}
          />
        )}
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
 * This level and every finished level after it reopen, and the completion points they
 * hold come off. Finishing them again earns those points back.
 */
function GoBack({ level, levels, onDone }: { level: Level; levels: Level[]; onDone: () => void }) {
  const { api, notify, pointsChanged } = useApp();
  const [asking, setAsking] = useState(false);
  const [busy, setBusy] = useState(false);

  const [left, setLeft] = useState("0");
  const leftCents = parseDollars(left);
  const leftTooMuch = leftCents != null && level.targetCents != null && level.targetCents > 0 && leftCents >= level.targetCents;
  const leftValid = leftCents !== undefined && !leftTooMuch;
  const reopening = levels.filter((l) => l.level >= level.level && l.status === "done");
  const pointsLost = reopening.filter((l) => l.payout === "paid").reduce((sum, l) => sum + l.completionPoints, 0);
  const last = reopening[reopening.length - 1]?.level ?? level.level;
  const which = last === level.level ? `level ${level.level}` : `levels ${level.level} to ${last}`;

  async function goBack() {
    setBusy(true);
    try {
      const result = await api.reopenLevel(level.level, leftCents ?? 0);
      notify(result.pointsLost > 0 ? `Back to level ${level.level}. −${result.pointsLost.toLocaleString()} points.` : `Back to level ${level.level}.`);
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
        {pointsLost > 0 && (
          <li>
            You'll lose <strong>{pointsLost.toLocaleString()} points</strong>, the points for {which}. Finishing again earns them back.
          </li>
        )}
        <li>{last === level.level ? `Level ${level.level} reopens.` : `Levels ${level.level} to ${last} reopen.`} Your saved amounts are kept.</li>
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
          {busy ? "Going back…" : pointsLost > 0 ? `Go back and lose ${pointsLost.toLocaleString()} points` : "Go back"}
        </button>
        <button className="secondary" disabled={busy} onClick={() => setAsking(false)}>
          Cancel
        </button>
      </div>
    </div>
  );
}

/** The money for a level that isn't done yet, active or coming up: any level can be filled in and completed. */
function LevelMoney({ level, onSaved }: { level: Level; onSaved: () => void }) {
  const { api, notify, pointsChanged } = useApp();
  const [target, setTarget] = useState(centsToInput(level.targetCents));
  const [progress, setProgress] = useState(centsToInput(level.progressCents));
  // "Complete" fills Saved so far with the target and locks it; unchecking unlocks it
  // and keeps the amount. Saving at the target finishes the level.
  const [complete, setComplete] = useState(false);
  const [saving, setSaving] = useState(false);

  const targetCents = parseDollars(target);
  const progressCents = complete ? targetCents : parseDollars(progress);
  const hasTarget = targetCents != null && targetCents > 0;
  const valid = targetCents !== undefined && progressCents !== undefined;
  const percent =
    level.targetCents && level.targetCents > 0 ? Math.min(100, Math.round(((level.progressCents ?? 0) / level.targetCents) * 100)) : 0;
  const finishes = valid && (complete || (hasTarget && progressCents != null && progressCents >= targetCents!));

  function toggleComplete(checked: boolean) {
    setComplete(checked);
    // Keep the target as the saved amount either way: locked while checked, editable after.
    if (hasTarget) setProgress(target);
  }

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (!valid) return;
    setSaving(true);
    try {
      const saved = await api.updateLevel(level.level, {
        ...(targetCents !== null ? { targetCents } : {}),
        ...(progressCents != null ? { progressCents } : {}),
        // With no target, Complete marks the level done.
        ...(complete && !hasTarget ? { moneyDone: true } : {}),
      });
      if (saved.status === "done") {
        notify(
          level.payout === "none"
            ? `Level ${level.level} done! +${saved.completionPoints.toLocaleString()} points`
            : `Level ${level.level} done again.`,
        );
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
      <form onSubmit={submit}>
        <div className="fields">
          <label className="field">
            <span>Target</span>
            <input value={target} onChange={(e) => setTarget(e.target.value)} inputMode="decimal" placeholder="Set an amount" aria-invalid={targetCents === undefined} />
          </label>
          <label className="field">
            <span>Saved so far</span>
            <input
              value={complete && hasTarget ? target : progress}
              onChange={(e) => setProgress(e.target.value)}
              readOnly={complete}
              inputMode="decimal"
              placeholder="$0"
              aria-invalid={progressCents === undefined}
            />
          </label>
        </div>
        <label className="toggle">
          <input type="checkbox" checked={complete} disabled={saving} onChange={(e) => toggleComplete(e.target.checked)} />
          <span>Complete{hasTarget ? ": I've saved the whole target" : ": this level is done"}</span>
        </label>
        {!valid && <p className="field-error">Enter amounts like 1000 or 250.50.</p>}
        {valid && !hasTarget && !complete && progressCents != null && progressCents > 0 && (
          <p className="note">Set a target too, so the road can show how far along you are.</p>
        )}
        <button className={finishes ? "" : "secondary"} disabled={!valid || saving}>
          {saving ? "Saving…" : finishes ? "Save and finish this level" : "Save"}
        </button>
      </form>
    </div>
  );
}
