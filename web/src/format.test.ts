import { describe, expect, it } from "vitest";
import { centsToInput, formatCents, formatDay, ordinal, parseDollars, relativeTime, timeLeft } from "./format";

describe("money", () => {
  it("formats cents, dropping .00", () => {
    expect(formatCents(200000)).toBe("$2,000");
    expect(formatCents(34999)).toBe("$349.99");
    expect(formatCents(5)).toBe("$0.05");
    expect(formatCents(null)).toBe("");
  });

  it("parses what people type", () => {
    expect(parseDollars("1,200.5")).toBe(120050);
    expect(parseDollars("$200")).toBe(20000);
    expect(parseDollars(" 19.99 ")).toBe(1999);
    expect(parseDollars("")).toBeNull();
    expect(parseDollars("abc")).toBeUndefined();
    expect(parseDollars("1.234")).toBeUndefined();
    expect(parseDollars("-5")).toBeUndefined();
  });

  it("round-trips through the input format", () => {
    for (const cents of [0, 5, 1999, 200000, 120050]) expect(parseDollars(centsToInput(cents))).toBe(cents);
    expect(centsToInput(null)).toBe("");
  });
});

describe("time", () => {
  const now = new Date("2026-12-17T12:00:00Z");

  it("counts down the 24-hour wait", () => {
    expect(timeLeft(new Date("2026-12-18T11:55:00Z"), now)).toBe("23h 55m");
    expect(timeLeft(new Date("2026-12-17T12:04:10Z"), now)).toBe("5m");
    expect(timeLeft(new Date("2026-12-17T12:00:00Z"), now)).toBeNull();
    expect(timeLeft(new Date("2026-12-17T11:00:00Z"), now)).toBeNull();
  });

  it("says how long ago", () => {
    expect(relativeTime(new Date("2026-12-17T11:59:30Z"), now)).toBe("just now");
    expect(relativeTime(new Date("2026-12-17T11:45:00Z"), now)).toBe("15m ago");
    expect(relativeTime(new Date("2026-12-17T09:00:00Z"), now)).toBe("3h ago");
    expect(relativeTime(new Date("2026-12-15T12:00:00Z"), now)).toBe("2d ago");
  });

  it("reads a day as a calendar date in any time zone", () => {
    expect(formatDay("2026-12-17")).toContain("17");
  });
});

it("writes ordinals", () => {
  expect([1, 2, 3, 4, 11, 12, 13, 21, 22, 101, 111].map(ordinal)).toEqual([
    "1st", "2nd", "3rd", "4th", "11th", "12th", "13th", "21st", "22nd", "101st", "111th",
  ]);
});
