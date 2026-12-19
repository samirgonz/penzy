import { useCallback, useEffect, useState, type FormEvent } from "react";
import { errorText, useApp, useLoad } from "../app-context";
import { ErrorCard, Loading, MicIcon } from "../App";
import { centsToInput, formatCents, parseDollars, relativeTime, timeLeft } from "../format";
import { useSpeech } from "../speech";
import type { Urge } from "../types";

function useNow(intervalMs = 30_000): Date {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const timer = setInterval(() => setNow(new Date()), intervalMs);
    return () => clearInterval(timer);
  }, [intervalMs]);
  return now;
}

export function UrgesPage() {
  const { api } = useApp();
  const urges = useLoad(() => api.urges(), [api]);
  const now = useNow();

  const waiting = urges.data?.filter((u) => u.status === "waiting") ?? [];
  const decided = urges.data?.filter((u) => u.status !== "waiting").slice(0, 20) ?? [];

  return (
    <>
      <h1 className="page-title">Urges</h1>
      <div className="split">
      <div className="split-side sticky">
        <NewUrge onCreated={urges.reload} />
      </div>
      <div className="split-main">

      {urges.error && !urges.data ? <ErrorCard error={urges.error} retry={urges.reload} /> : null}
      {!urges.data && !urges.error && <Loading />}

      {urges.data && (
        <>
          <h2 className="section-title">Waiting</h2>
          {waiting.length === 0 ? (
            <p className="muted empty">Nothing waiting. Log the next urge when it hits.</p>
          ) : (
            waiting.map((u) => <WaitingUrge key={u.id} urge={u} now={now} onChanged={urges.reload} />)
          )}

          {decided.length > 0 && (
            <>
              <h2 className="section-title">Decided</h2>
              <ul className="list card">
                {decided.map((u) => (
                  <li key={u.id} className="list-row">
                    <span>
                      <strong>{u.item}</strong>
                      {u.priceCents !== null && <span className="muted"> · {formatCents(u.priceCents)}</span>}
                    </span>
                    <span className={`chip ${u.status}`}>{u.status === "skipped" ? "Skipped · +25" : u.status}</span>
                  </li>
                ))}
              </ul>
            </>
          )}
        </>
      )}
      </div>
      </div>
    </>
  );
}

function NewUrge({ onCreated }: { onCreated: () => void }) {
  const { api, notify } = useApp();
  const [item, setItem] = useState("");
  const [price, setPrice] = useState("");
  const [transcript, setTranscript] = useState<string | null>(null);
  const [parsing, setParsing] = useState(false);
  const [saving, setSaving] = useState(false);

  const onTranscript = useCallback(
    async (text: string) => {
      setTranscript(text);
      setParsing(true);
      try {
        const parsed = await api.parseUrge(text.slice(0, 500));
        setItem(parsed.item);
        setPrice(centsToInput(parsed.priceCents));
      } catch (error) {
        notify(errorText(error), "bad");
      } finally {
        setParsing(false);
      }
    },
    [api, notify],
  );
  const speech = useSpeech(onTranscript);

  const priceCents = parseDollars(price);
  const valid = item.trim().length > 0 && item.trim().length <= 120 && priceCents !== undefined;

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (!valid) return;
    setSaving(true);
    try {
      await api.createUrge({ item: item.trim(), priceCents: priceCents ?? null, transcript });
      notify("Logged. Come back in 24 hours to decide.");
      setItem("");
      setPrice("");
      setTranscript(null);
      onCreated();
    } catch (error) {
      notify(errorText(error), "bad");
    } finally {
      setSaving(false);
    }
  }

  return (
    <form className="card" onSubmit={submit}>
      <h2>Log an urge</h2>
      <p className="muted">
        {speech.supported ? "Say it, for example \"I want to buy a jacket, it's two hundred dollars\", or type it." : "What do you feel like buying?"}
      </p>
      {speech.supported && (
        <button
          type="button"
          className={speech.listening ? "mic listening" : "mic"}
          onClick={speech.listening ? speech.stop : speech.start}
          disabled={parsing}
          aria-pressed={speech.listening}
        >
          <MicIcon />
          {speech.listening ? "Listening… tap to stop" : parsing ? "Understanding…" : "Tap and talk"}
        </button>
      )}
      {speech.error && <p className="field-error">{speech.error}</p>}
      {transcript && <p className="transcript">“{transcript}”</p>}

      <div className="fields">
        <label className="field grow">
          <span>Item</span>
          <input value={item} onChange={(e) => setItem(e.target.value)} maxLength={120} placeholder="Jacket" required />
        </label>
        <label className="field price">
          <span>Price</span>
          <input
            value={price}
            onChange={(e) => setPrice(e.target.value)}
            inputMode="decimal"
            placeholder="$200"
            aria-invalid={priceCents === undefined}
          />
        </label>
      </div>
      {priceCents === undefined && <p className="field-error">Enter a price like 200 or 19.99, or leave it empty.</p>}
      <button className="primary wide" disabled={!valid || saving}>
        {saving ? "Saving…" : "Start the 24-hour wait"}
      </button>
    </form>
  );
}

function WaitingUrge({ urge, now, onChanged }: { urge: Urge; now: Date; onChanged: () => void }) {
  const { api, notify, pointsChanged } = useApp();
  const [busy, setBusy] = useState(false);
  const left = timeLeft(new Date(urge.decideAfter), now);

  async function decide(decision: "skip" | "buy" | "cancel") {
    if (decision === "buy" && !window.confirm(`Mark "${urge.item}" as bought? Today won't count as a clean day.`)) return;
    setBusy(true);
    try {
      await api.decideUrge(urge.id, decision);
      notify(decision === "skip" ? "Skipped! +25 points" : decision === "buy" ? "Noted. Enjoy it." : "Removed.");
      if (decision !== "cancel") pointsChanged();
      onChanged();
    } catch (error) {
      notify(errorText(error), "bad");
      onChanged();
    } finally {
      setBusy(false);
    }
  }

  return (
    <article className="card urge">
      <div className="urge-head">
        <h3>{urge.item}</h3>
        {urge.priceCents !== null && <span className="price-tag">{formatCents(urge.priceCents)}</span>}
      </div>
      {urge.goalDelayDays !== null && (
        <p className="goal-delay">
          Buying this pushes your goal back about <strong>{urge.goalDelayDays} {urge.goalDelayDays === 1 ? "day" : "days"}</strong>.
        </p>
      )}
      <p className="muted small">Logged {relativeTime(new Date(urge.loggedAt), now)}</p>
      {left ? (
        <div className="wait">
          <span className="wait-time">{left}</span> left before you decide
        </div>
      ) : (
        <div className="actions">
          <button className="primary" disabled={busy} onClick={() => decide("skip")}>
            Skip it · +25
          </button>
          <button className="secondary" disabled={busy} onClick={() => decide("buy")}>
            I bought it
          </button>
        </div>
      )}
      <button className="link" disabled={busy} onClick={() => decide("cancel")}>
        Remove
      </button>
    </article>
  );
}
