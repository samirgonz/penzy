import { useMemo, useState, type FormEvent } from "react";
import { errorText, useApp, useLoad } from "../app-context";
import { ErrorCard, Loading } from "../App";
import { signOut } from "../auth";
import type { Me, Sharing } from "../types";

export function SettingsPage() {
  const { api } = useApp();
  const me = useLoad(() => api.me(), [api]);
  const sharing = useLoad(() => api.sharing(), [api]);

  return (
    <>
      <h1 className="page-title">Settings</h1>
      <div className="settings-grid">
      {me.data ? <Profile me={me.data} onSaved={me.reload} /> : me.error ? <ErrorCard error={me.error} retry={me.reload} /> : <Loading />}
      {sharing.data ? (
        <SharingCard sharing={sharing.data} onSaved={sharing.reload} />
      ) : sharing.error ? (
        <ErrorCard error={sharing.error} retry={sharing.reload} />
      ) : null}
      <section className="card">
        <h2>Account</h2>
        <button className="secondary" onClick={() => void signOut()}>
          Sign out
        </button>
      </section>
      </div>
    </>
  );
}

function zones(): string[] {
  const intl = Intl as unknown as { supportedValuesOf?: (key: string) => string[] };
  return intl.supportedValuesOf?.("timeZone") ?? [];
}

function Profile({ me, onSaved }: { me: Me; onSaved: () => void }) {
  const { api, notify } = useApp();
  const [name, setName] = useState(me.displayName);
  const [zone, setZone] = useState(me.timeZone);
  const [saving, setSaving] = useState(false);
  const deviceZone = Intl.DateTimeFormat().resolvedOptions().timeZone;
  const allZones = useMemo(() => {
    const list = zones();
    return list.includes(me.timeZone) ? list : [me.timeZone, ...list];
  }, [me.timeZone]);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setSaving(true);
    try {
      await api.updateMe({ displayName: name.trim(), timeZone: zone });
      localStorage.setItem(`penzy.timeZoneSet.${me.id}`, "1");
      notify("Saved.");
      onSaved();
    } catch (error) {
      notify(errorText(error), "bad");
    } finally {
      setSaving(false);
    }
  }

  const changed = name.trim() !== me.displayName || zone !== me.timeZone;
  return (
    <form className="card" onSubmit={submit}>
      <h2>Profile</h2>
      <label className="field">
        <span>Name your friends see</span>
        <input value={name} onChange={(e) => setName(e.target.value)} maxLength={80} required />
      </label>
      <label className="field">
        <span>Time zone (decides when your day starts)</span>
        <select value={zone} onChange={(e) => setZone(e.target.value)}>
          {allZones.map((z) => (
            <option key={z} value={z}>
              {z.replace(/_/g, " ")}
            </option>
          ))}
        </select>
      </label>
      {deviceZone && deviceZone !== zone && (
        <button type="button" className="link" onClick={() => setZone(deviceZone)}>
          Use this device's time zone ({deviceZone.replace(/_/g, " ")})
        </button>
      )}
      <button className="primary" disabled={!changed || saving || name.trim() === ""}>
        {saving ? "Saving…" : "Save"}
      </button>
    </form>
  );
}

const sharingOptions: { key: keyof Sharing; label: string }[] = [
  { key: "shareCheckins", label: "Daily check-ins" },
  { key: "shareUrges", label: "Urges I skip (never the item or price)" },
  { key: "shareGoalFirst", label: "Paying my goal first (never the amount)" },
];

function SharingCard({ sharing, onSaved }: { sharing: Sharing; onSaved: () => void }) {
  const { api, notify } = useApp();
  const [saving, setSaving] = useState(false);

  async function toggle(key: keyof Sharing, value: boolean) {
    setSaving(true);
    try {
      await api.updateSharing({ [key]: value });
      onSaved();
    } catch (error) {
      notify(errorText(error), "bad");
    } finally {
      setSaving(false);
    }
  }

  return (
    <section className="card">
      <h2>What your circle sees</h2>
      <p className="muted">Your points, level and streak are always shared with your circle, and clean days and finished levels show in their activity. Choose what else shows:</p>
      {sharingOptions.map((o) => (
        <label key={o.key} className="toggle">
          <input type="checkbox" checked={sharing[o.key]} disabled={saving} onChange={(e) => toggle(o.key, e.target.checked)} />
          <span>{o.label}</span>
        </label>
      ))}
    </section>
  );
}
