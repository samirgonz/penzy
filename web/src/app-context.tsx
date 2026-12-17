import { createContext, useContext, useEffect, useState, type DependencyList } from "react";
import { ApiError, type Api } from "./api";

export type Tone = "good" | "bad";

export interface AppContextValue {
  api: Api;
  /** Shows a short message at the bottom of the screen. */
  notify: (text: string, tone?: Tone) => void;
  /** Call after anything that changes points, so the header refreshes. */
  pointsChanged: () => void;
  pointsVersion: number;
}

export const AppContext = createContext<AppContextValue | null>(null);

export function useApp(): AppContextValue {
  const value = useContext(AppContext);
  if (!value) throw new Error("useApp outside AppContext");
  return value;
}

export interface Loaded<T> {
  data: T | undefined;
  error: unknown;
  loading: boolean;
  reload: () => void;
}

/** Runs `load` when deps change (or on reload) and keeps the last result while reloading. */
export function useLoad<T>(load: () => Promise<T>, deps: DependencyList): Loaded<T> {
  const [state, setState] = useState<{ data?: T; error?: unknown; loading: boolean }>({ loading: true });
  const [version, setVersion] = useState(0);

  useEffect(() => {
    let live = true;
    setState((s) => ({ ...s, loading: true }));
    load().then(
      (data) => live && setState({ data, loading: false }),
      (error) => live && setState((s) => ({ data: s.data, error, loading: false })),
    );
    return () => {
      live = false;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [...deps, version]);

  return { data: state.data, error: state.error, loading: state.loading, reload: () => setVersion((v) => v + 1) };
}

export function errorText(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  return "Something went wrong. Try again.";
}
