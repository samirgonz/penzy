import type { KeyboardEvent } from "react";
import { levelFraction, progressDistance, ROAD, roadGeometry } from "../road";
import type { Level } from "../types";

// Short names for the stops on the road; the full name is in the details below it.
const shortNames: Record<number, string> = {
  1: "Starter fund",
  2: "Debt free",
  3: "Full emergency fund",
  4: "Invest for retirement",
  5: "College savings",
  6: "Home paid off",
  7: "Wealth and giving",
};

export function RoadView({ levels, selected, onSelect }: { levels: Level[]; selected: number; onSelect: (level: number) => void }) {
  const road = roadGeometry(levels.length);
  const doneCount = levels.filter((l) => l.status === "done").length;
  const current = levels.find((l) => l.status === "active");
  const fraction = current ? levelFraction(current) : 0;
  // The green is the whole road drawn as one dash as long as the distance travelled.
  const travelled = progressDistance(levels.length, doneCount, fraction);
  const r = ROAD.spacing / 2;
  const finishOnRight = road.finish.x > ROAD.width / 2;

  const keyDown = (level: number) => (e: KeyboardEvent<SVGGElement>) => {
    if (e.key === "Enter" || e.key === " ") {
      e.preventDefault();
      onSelect(level);
    }
  };

  return (
    <svg className="roadmap" viewBox={`0 0 ${ROAD.width} ${road.height}`} role="group" aria-label="Your road through the seven levels">
      <path className="road-edge" d={road.path} />
      <path className="road-asphalt" d={road.path} />
      {travelled > 0 && (
        <path
          className="road-travelled"
          d={road.path}
          pathLength={road.length}
          strokeDasharray={`${travelled} ${road.length}`}
        />
      )}
      <path className="road-centre" d={road.path} />

      <g className="road-start" aria-hidden="true">
        <circle cx={road.start.x} cy={road.start.y} r={7} />
        <text x={road.start.x + 14} y={road.start.y - 16}>
          Start
        </text>
      </g>

      <g className="road-finish" aria-hidden="true" transform={`translate(${road.finish.x} ${road.finish.y})`}>
        <line x1={0} y1={6} x2={0} y2={-26} />
        <path d="M 0 -26 h 18 l -5 6 l 5 6 h -18 z" />
        <text x={finishOnRight ? -10 : 24} y={-14} textAnchor={finishOnRight ? "end" : "start"}>
          Finish
        </text>
      </g>

      {levels.map((level, i) => {
        const stop = road.stops[i];
        const isSelected = level.level === selected;
        const labelX = stop.side === "right" ? stop.x - r - 12 : stop.x + r + 12;
        const anchor = stop.side === "right" ? "end" : "start";
        return (
          <g
            key={level.level}
            className={`stop ${level.status}${isSelected ? " selected" : ""}`}
            role="button"
            tabIndex={0}
            aria-pressed={isSelected}
            aria-label={`Level ${level.level}: ${level.name}, ${level.status === "done" ? "done" : level.status === "active" ? "current level" : "upcoming"}`}
            onClick={() => onSelect(level.level)}
            onKeyDown={keyDown(level.level)}
          >
            <text className="stop-label" x={labelX} y={stop.y - 2} textAnchor={anchor}>
              {shortNames[level.level] ?? level.name}
            </text>
            <text className="stop-sub" x={labelX} y={stop.y + 14} textAnchor={anchor}>
              {level.status === "done"
                ? "Done"
                : level.status === "active"
                  ? level.targetCents
                    ? `You are here · ${Math.floor(fraction * 100)}%`
                    : "You are here"
                  : `Level ${level.level}`}
            </text>
            {level.status === "active" && <circle className="stop-pulse" cx={stop.x} cy={stop.y} r={22} />}
            <circle className="stop-ring" cx={stop.x} cy={stop.y} r={isSelected ? 21 : 18} />
            <circle className="stop-dot" cx={stop.x} cy={stop.y} r={15} />
            <text className="stop-number" x={stop.x} y={stop.y + 5} textAnchor="middle">
              {level.status === "done" ? "✓" : level.level}
            </text>
          </g>
        );
      })}
    </svg>
  );
}
