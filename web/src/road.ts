// Geometry of the roadmap's winding road: horizontal stretches joined by U-turns, one
// level at the outer edge of each turn. Pure numbers, so it can be tested.

export const ROAD = {
  width: 360,
  top: 36,
  /** Vertical distance between two stretches; a U-turn's radius is half of it. */
  spacing: 72,
  left: 28,
  right: 332,
};

const R = ROAD.spacing / 2;
/** A straight stretch from the start (top left) to the first turn. */
const FIRST_STRAIGHT = ROAD.right - R - ROAD.left;
/** A straight stretch between two turns. */
const MIDDLE_STRAIGHT = ROAD.right - ROAD.left - 2 * R;
/** The last straight, from the last turn to the finish at the edge. */
const LAST_STRAIGHT = FIRST_STRAIGHT;
const TURN = Math.PI * R;

export interface Stop {
  /** 1-based level number. */
  level: number;
  x: number;
  y: number;
  side: "left" | "right";
}

export interface RoadGeometry {
  height: number;
  /** The whole road, from the start (top left) to the finish. */
  path: string;
  /** Length of `path`, in the same units. */
  length: number;
  stops: Stop[];
  start: { x: number; y: number };
  finish: { x: number; y: number };
}

function laneY(k: number): number {
  return ROAD.top + k * ROAD.spacing;
}

export function roadGeometry(levels: number): RoadGeometry {
  const stops: Stop[] = [];
  const parts = [`M ${ROAD.left} ${laneY(0)}`];
  for (let k = 0; k < levels; k++) {
    const right = k % 2 === 0;
    const turnX = right ? ROAD.right - R : ROAD.left + R;
    stops.push({ level: k + 1, x: right ? ROAD.right : ROAD.left, y: laneY(k) + R, side: right ? "right" : "left" });
    parts.push(`H ${turnX}`, `A ${R} ${R} 0 0 ${right ? 1 : 0} ${turnX} ${laneY(k + 1)}`);
  }
  const finishX = levels % 2 === 0 ? ROAD.right : ROAD.left;
  parts.push(`H ${finishX}`);
  return {
    height: laneY(levels) + ROAD.top,
    path: parts.join(" "),
    length: roadLength(levels),
    stops,
    start: { x: ROAD.left, y: laneY(0) },
    finish: { x: finishX, y: laneY(levels) },
  };
}

export function roadLength(levels: number): number {
  if (levels === 0) return 0;
  return FIRST_STRAIGHT + levels * TURN + (levels - 1) * MIDDLE_STRAIGHT + LAST_STRAIGHT;
}

/** Distance along the road from the start to a level's stop (the middle of its U-turn). */
export function stopDistance(level: number): number {
  const k = level - 1;
  return FIRST_STRAIGHT + k * (TURN + MIDDLE_STRAIGHT) + TURN / 2;
}

/**
 * How far along the road you are: through every finished level, then `fraction` (0 to 1)
 * of the way from the last finished stop (or the start) to the current level's stop.
 * With every level finished, the whole road to the finish.
 */
export function progressDistance(levels: number, doneCount: number, fraction: number): number {
  if (doneCount >= levels) return roadLength(levels);
  const from = doneCount === 0 ? 0 : stopDistance(doneCount);
  const to = stopDistance(doneCount + 1);
  const f = Number.isFinite(fraction) ? Math.min(1, Math.max(0, fraction)) : 0;
  return from + f * (to - from);
}

/**
 * Share of the current level's target saved, 0 with no target yet. The active level's
 * moneyDone is ignored: it can be left over from an older rule, and marking a level done
 * now finishes it.
 */
export function levelFraction(level: { targetCents: number | null; progressCents: number | null }): number {
  if (!level.targetCents || level.targetCents <= 0) return 0;
  return Math.min(1, Math.max(0, (level.progressCents ?? 0) / level.targetCents));
}
