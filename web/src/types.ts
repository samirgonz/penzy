// The schemas in api/openapi.yaml. Money is in cents; times are ISO 8601 UTC strings;
// `day` is a date in the user's own time zone.

export interface Me {
  id: string;
  displayName: string;
  timeZone: string;
  activeLevel: number;
}

export interface Sharing {
  shareUrges: boolean;
  shareGoalFirst: boolean;
  shareCheckins: boolean;
}

export type LevelStatus = "upcoming" | "active" | "done";

/** none: never completed; paid: completion points held; clawed: taken back once, never paid again. */
export type Payout = "none" | "paid" | "clawed";

export interface Level {
  level: number;
  name: string;
  status: LevelStatus;
  completionPoints: number;
  targetCents: number | null;
  progressCents: number | null;
  moneyDone: boolean;
  completedAt: string | null;
  payout: Payout;
}

export interface Reopened {
  levels: Level[];
  pointsLost: number;
  totalPoints: number;
}

export interface Today {
  day: string;
  checkedIn: boolean;
  cleanDay: boolean | null;
  goalFirst: "moved" | "nothing" | null;
  waitingUrges: number;
  pointsToday: number;
}

export interface Award {
  awarded: boolean;
  basePoints: number;
  multiplier: number;
  points: number;
  totalPoints: number;
}

export type UrgeStatus = "waiting" | "skipped" | "bought" | "cancelled";

export interface Urge {
  id: string;
  item: string;
  priceCents: number | null;
  status: UrgeStatus;
  loggedAt: string;
  decideAfter: string;
  decidedAt: string | null;
  goalDelayDays: number | null;
}

export interface ParsedUrge {
  item: string;
  priceCents: number | null;
}

export interface Points {
  total: number;
  thisMonth: number;
  streakDays: number;
  multiplier: number;
  freezesLeftThisMonth: number;
}

export interface CircleMember {
  userId: string;
  displayName: string;
  rank: number;
  points: number;
  level: number;
  streakDays: number;
  isMe: boolean;
}

export interface CircleProfile extends CircleMember {
  levelName: string;
  sharedConnections: { userId: string; displayName: string }[];
  hiddenConnections: number;
}

export type FeedKind = "checkin" | "clean_day" | "urge_skipped" | "goal_first" | "level_complete";

export interface FeedItem {
  userId: string;
  displayName: string;
  kind: FeedKind;
  points: number;
  at: string;
}

export interface Invite {
  code: string;
  expiresAt: string;
}
