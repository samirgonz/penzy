import { describe, expect, it } from "vitest";
import { levelFraction, progressDistance, ROAD, roadGeometry, roadLength, stopDistance } from "./road";

describe("road", () => {
  const road = roadGeometry(7);
  const r = ROAD.spacing / 2;

  it("puts the seven stops on alternate sides, one per turn, going down", () => {
    expect(road.stops.map((s) => s.side)).toEqual(["right", "left", "right", "left", "right", "left", "right"]);
    expect(road.stops.map((s) => s.x)).toEqual([332, 28, 332, 28, 332, 28, 332]);
    const ys = road.stops.map((s) => s.y);
    expect(ys).toEqual([...ys].sort((a, b) => a - b));
    expect(ys[1] - ys[0]).toBe(ROAD.spacing);
  });

  it("starts top left and finishes after the last turn", () => {
    expect(road.start).toEqual({ x: ROAD.left, y: ROAD.top });
    expect(road.finish).toEqual({ x: ROAD.left, y: ROAD.top + 7 * ROAD.spacing });
    expect(road.height).toBe(ROAD.top * 2 + 7 * ROAD.spacing);
  });

  it("draws one U-turn per level and knows its length", () => {
    expect(road.path.match(/A /g)).toHaveLength(7);
    expect(road.path.startsWith(`M ${ROAD.left} ${ROAD.top}`)).toBe(true);
    // 268 to the first turn, 7 half circles, 6 straights of 232 between them, 268 to the finish.
    expect(road.length).toBeCloseTo(268 + 7 * Math.PI * r + 6 * 232 + 268, 6);
    expect(roadLength(7)).toBe(road.length);
  });

  it("puts each stop halfway round its turn", () => {
    expect(stopDistance(1)).toBeCloseTo(268 + (Math.PI * r) / 2, 6);
    expect(stopDistance(2) - stopDistance(1)).toBeCloseTo(Math.PI * r + 232, 6);
  });

  it("colours the road up to the share saved for the current level", () => {
    expect(progressDistance(7, 0, 0)).toBe(0);
    expect(progressDistance(7, 0, 0.13)).toBeCloseTo(0.13 * stopDistance(1), 6);
    expect(progressDistance(7, 0, 1)).toBeCloseTo(stopDistance(1), 6);
    const between = stopDistance(3) - stopDistance(2);
    expect(progressDistance(7, 2, 0)).toBeCloseTo(stopDistance(2), 6);
    expect(progressDistance(7, 2, 0.5)).toBeCloseTo(stopDistance(2) + between / 2, 6);
    expect(progressDistance(7, 2, 7)).toBeCloseTo(stopDistance(3), 6); // capped
    expect(progressDistance(7, 2, Number.NaN)).toBeCloseTo(stopDistance(2), 6);
    expect(progressDistance(7, 7, 0)).toBe(road.length);
  });

  it("works out the share saved", () => {
    expect(levelFraction({ targetCents: 100_000, progressCents: 13_000, moneyDone: false })).toBeCloseTo(0.13, 6);
    expect(levelFraction({ targetCents: 100_000, progressCents: 250_000, moneyDone: false })).toBe(1);
    expect(levelFraction({ targetCents: null, progressCents: 5_000, moneyDone: false })).toBe(0);
    expect(levelFraction({ targetCents: 0, progressCents: 0, moneyDone: false })).toBe(0);
    expect(levelFraction({ targetCents: null, progressCents: null, moneyDone: true })).toBe(1);
  });
});
