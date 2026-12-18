import type {
  Award, CircleMember, CircleProfile, FeedItem, Invite, Level, Me, ParsedUrge, Points, Reopened, Sharing, Today, Urge, UrgeStatus,
} from "./types";

/** An error response from the API (the Error schema), or a network failure (status 0). */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string;

  constructor(status: number, code: string, message: string) {
    super(message);
    this.status = status;
    this.code = code;
  }
}

export interface ApiOptions {
  baseUrl: string;
  getToken: () => Promise<string>;
  /** Called with true while waiting for the paused database to resume, false when done. */
  onWaking?: (waking: boolean) => void;
  sleep?: (ms: number) => Promise<void>;
}

/** How many times a 503 (database resuming from auto-pause) is retried, 15 s apart. */
export const WAKE_RETRIES = 6;
const WAKE_DELAY_MS = 15_000;

export function createApi({ baseUrl, getToken, onWaking, sleep = (ms) => new Promise((r) => setTimeout(r, ms)) }: ApiOptions) {
  async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
    let waking = false;
    try {
      for (let attempt = 0; ; attempt++) {
        const token = await getToken();
        let response: Response;
        try {
          response = await fetch(baseUrl + path, {
            method,
            headers: {
              Authorization: `Bearer ${token}`,
              ...(body === undefined ? {} : { "Content-Type": "application/json" }),
            },
            body: body === undefined ? undefined : JSON.stringify(body),
          });
        } catch {
          throw new ApiError(0, "network", "Can't reach Penzy. Check your connection and try again.");
        }

        if (response.status === 503 && attempt < WAKE_RETRIES) {
          if (!waking) onWaking?.((waking = true));
          await sleep(WAKE_DELAY_MS);
          continue;
        }
        if (response.status === 204) return undefined as T;

        const text = await response.text();
        let data: unknown;
        try {
          data = text ? JSON.parse(text) : undefined;
        } catch {
          data = undefined;
        }
        if (!response.ok) {
          const error = data as { code?: string; message?: string } | undefined;
          throw new ApiError(response.status, error?.code ?? "error", error?.message ?? `Request failed (${response.status}).`);
        }
        return data as T;
      }
    } finally {
      if (waking) onWaking?.(false);
    }
  }

  const enc = encodeURIComponent;
  return {
    me: () => request<Me>("GET", "/me"),
    updateMe: (changes: { displayName?: string; timeZone?: string }) => request<Me>("PATCH", "/me", changes),
    sharing: () => request<Sharing>("GET", "/me/sharing"),
    updateSharing: (changes: Partial<Sharing>) => request<Sharing>("PUT", "/me/sharing", changes),

    roadmap: () => request<Level[]>("GET", "/roadmap"),
    updateLevel: (level: number, changes: { targetCents?: number; progressCents?: number; moneyDone?: boolean }) =>
      request<Level>("PUT", `/roadmap/levels/${level}`, changes),
    reopenLevel: (level: number, progressCents = 0) =>
      request<Reopened>("POST", `/roadmap/levels/${level}/reopen`, { progressCents }),

    today: () => request<Today>("GET", "/today"),
    checkIn: () => request<Award>("POST", "/today/checkin"),
    cleanDay: (clean: boolean) => request<Award>("POST", "/today/clean-day", { clean }),
    goalFirst: (action: "moved" | "nothing") => request<Award>("POST", "/today/goal-first", { action }),

    parseUrge: (transcript: string) => request<ParsedUrge>("POST", "/urges/parse", { transcript }),
    urges: (status?: UrgeStatus) => request<Urge[]>("GET", status ? `/urges?status=${status}` : "/urges"),
    createUrge: (urge: { item: string; priceCents: number | null; transcript: string | null }) =>
      request<Urge>("POST", "/urges", urge),
    decideUrge: (id: string, decision: "skip" | "buy" | "cancel") =>
      request<Urge>("POST", `/urges/${enc(id)}/decision`, { decision }),

    points: () => request<Points>("GET", "/points"),

    leaderboard: (period: "month" | "all") => request<CircleMember[]>("GET", `/circle/leaderboard?period=${period}`),
    feed: (limit = 20) => request<FeedItem[]>("GET", `/circle/feed?limit=${limit}`),
    person: (userId: string) => request<CircleProfile>("GET", `/circle/people/${enc(userId)}`),
    removePerson: (userId: string) => request<void>("DELETE", `/circle/people/${enc(userId)}`),
    createInvite: () => request<Invite>("POST", "/circle/invites"),
    redeemInvite: (code: string, shareBack: boolean) =>
      request<CircleMember>("POST", `/circle/invites/${enc(code)}/redeem`, { shareBack }),
  };
}

export type Api = ReturnType<typeof createApi>;
