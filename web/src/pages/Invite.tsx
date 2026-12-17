import { useState } from "react";
import { ApiError } from "../api";
import { errorText, useApp } from "../app-context";
import { Link } from "../router";
import type { CircleMember } from "../types";

export function InvitePage({ code }: { code: string }) {
  const { api } = useApp();
  const [shareBack, setShareBack] = useState(true);
  const [busy, setBusy] = useState(false);
  const [joined, setJoined] = useState<CircleMember | null>(null);
  const [error, setError] = useState<string | null>(null);

  async function join() {
    setBusy(true);
    setError(null);
    try {
      setJoined(await api.redeemInvite(code, shareBack));
    } catch (e) {
      setError(
        e instanceof ApiError && e.status === 404
          ? "This invite has already been used, has expired, or is your own. Ask your friend for a new link."
          : errorText(e),
      );
    } finally {
      setBusy(false);
    }
  }

  if (joined) {
    return (
      <section className="card">
        <h1>You're connected</h1>
        <p>
          You can now see <strong>{joined.displayName}</strong>'s points, level and streak
          {shareBack ? ", and they can see yours" : ""}.
        </p>
        <Link to="/circle" className="button-link">
          Go to your circle
        </Link>
      </section>
    );
  }

  return (
    <section className="card">
      <h1>Join a friend's circle</h1>
      <p>Accepting lets you see your friend's points, level and streak. Nobody ever sees anyone else's money amounts.</p>
      <label className="toggle">
        <input type="checkbox" checked={shareBack} onChange={(e) => setShareBack(e.target.checked)} />
        <span>Let them see my progress too</span>
      </label>
      {error && <p className="field-error">{error}</p>}
      <button className="primary wide" disabled={busy} onClick={join}>
        {busy ? "Joining…" : "Accept invite"}
      </button>
    </section>
  );
}
