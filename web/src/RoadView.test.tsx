import { describe, expect, it } from "vitest";
import { renderToStaticMarkup } from "react-dom/server";
import { RoadView } from "./pages/RoadView";
import { roadLength, stopDistance } from "./road";
import type { Level } from "./types";

function levels(done: number, targetCents: number | null, progressCents: number | null): Level[] {
  return [1, 2, 3, 4, 5, 6, 7].map((n) => ({
    level: n,
    name: `Level ${n}`,
    status: n <= done ? "done" : n === done + 1 ? "active" : "upcoming",
    completionPoints: 500,
    targetCents: n === done + 1 ? targetCents : null,
    progressCents: n === done + 1 ? progressCents : null,
    moneyDone: n <= done,
    completedAt: null,
    payout: n <= done ? "paid" : "none",
  }));
}

function green(markup: string): number | null {
  const m = markup.match(/class="road-travelled"[^>]*stroke-dasharray="([\d.]+) /);
  return m ? Number(m[1]) : null;
}

describe("RoadView", () => {
  it.each([
    [25_000, 0.25],
    [50_000, 0.5],
    [99_000, 0.99],
  ])("colours %i of $1,000 as that share of the road to the current stop", (saved, share) => {
    const markup = renderToStaticMarkup(<RoadView levels={levels(0, 100_000, saved)} selected={1} onSelect={() => {}} />);
    expect(green(markup)).toBeCloseTo(share * stopDistance(1), 3);
    expect(markup).toContain(`You are here · ${Math.floor(share * 100)}%`);
  });

  it("ignores a money-done flag left on the current level", () => {
    const stale = levels(0, 100_000, 25_000).map((l) => (l.level === 1 ? { ...l, moneyDone: true } : l));
    expect(green(renderToStaticMarkup(<RoadView levels={stale} selected={1} onSelect={() => {}} />))).toBeCloseTo(0.25 * stopDistance(1), 3);
  });

  it("starts from the last finished stop", () => {
    const markup = renderToStaticMarkup(<RoadView levels={levels(1, 200_000, 50_000)} selected={2} onSelect={() => {}} />);
    expect(green(markup)).toBeCloseTo(stopDistance(1) + 0.25 * (stopDistance(2) - stopDistance(1)), 3);
  });

  it("shows no green before anything is saved, and the whole road at the end", () => {
    expect(green(renderToStaticMarkup(<RoadView levels={levels(0, 100_000, 0)} selected={1} onSelect={() => {}} />))).toBeNull();
    expect(green(renderToStaticMarkup(<RoadView levels={levels(7, null, null)} selected={7} onSelect={() => {}} />))).toBeCloseTo(roadLength(7), 3);
  });
});
