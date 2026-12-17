import type { FeedKind } from "./types";

/** 123456 -> "$1,234.56"; whole dollars drop the cents: 200000 -> "$2,000". */
export function formatCents(cents: number | null | undefined): string {
  if (cents === null || cents === undefined) return "";
  const dollars = Math.abs(cents) / 100;
  const text = dollars.toLocaleString("en-US", {
    minimumFractionDigits: cents % 100 === 0 ? 0 : 2,
    maximumFractionDigits: 2,
  });
  return `${cents < 0 ? "-" : ""}$${text}`;
}

/** "1,200.5" or "$1200" -> 120050; "" -> null; anything else -> undefined (invalid). */
export function parseDollars(input: string): number | null | undefined {
  const text = input.trim().replace(/^\$/, "").replace(/,/g, "").trim();
  if (text === "") return null;
  if (!/^\d+(\.\d{1,2})?$/.test(text)) return undefined;
  const [whole, fraction = ""] = text.split(".");
  return Number(whole) * 100 + Number(fraction.padEnd(2, "0"));
}

/** Cents -> the text a money input shows: 120050 -> "1200.50", 200000 -> "2000". */
export function centsToInput(cents: number | null): string {
  if (cents === null) return "";
  return cents % 100 === 0 ? String(cents / 100) : (cents / 100).toFixed(2);
}

/** Time until `until`: "23h 05m", "4m", or null once it has passed. */
export function timeLeft(until: Date, now: Date): string | null {
  const minutes = Math.ceil((until.getTime() - now.getTime()) / 60_000);
  if (minutes <= 0) return null;
  const h = Math.floor(minutes / 60);
  const m = minutes % 60;
  return h > 0 ? `${h}h ${String(m).padStart(2, "0")}m` : `${m}m`;
}

/** "just now", "5m ago", "3h ago", "2d ago", then the date. */
export function relativeTime(at: Date, now: Date): string {
  const seconds = Math.round((now.getTime() - at.getTime()) / 1000);
  if (seconds < 60) return "just now";
  if (seconds < 3600) return `${Math.floor(seconds / 60)}m ago`;
  if (seconds < 86_400) return `${Math.floor(seconds / 3600)}h ago`;
  if (seconds < 7 * 86_400) return `${Math.floor(seconds / 86_400)}d ago`;
  return at.toLocaleDateString(undefined, { month: "short", day: "numeric" });
}

export const feedText: Record<FeedKind, string> = {
  checkin: "checked in",
  clean_day: "had a clean day",
  urge_skipped: "skipped an urge",
  goal_first: "paid their goal first",
  level_complete: "finished a level",
};

/** 1 -> "1st", 2 -> "2nd", 11 -> "11th". */
export function ordinal(n: number): string {
  const tens = n % 100;
  if (tens >= 11 && tens <= 13) return `${n}th`;
  return `${n}${["th", "st", "nd", "rd"][n % 10] ?? "th"}`;
}

/** "2026-12-17" -> "Thursday, December 17" (read as a calendar date, not a UTC instant). */
export function formatDay(day: string): string {
  const [y, m, d] = day.split("-").map(Number);
  return new Date(y, m - 1, d).toLocaleDateString(undefined, { weekday: "long", month: "long", day: "numeric" });
}
