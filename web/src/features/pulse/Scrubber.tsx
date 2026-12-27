import { memo, useState } from "react";
import type { PulseManifest } from "../../api/types";
import { useView } from "../../state/view";
import { formatClock, formatReplayTime } from "./geometry";
import { SLOW_MOTION, kindOf } from "./reel";
import type { PulseHud } from "./usePulseStream";

const SPEEDS = [SLOW_MOTION, 1, 4, 16];

/** Play/pause, slow motion to 16×, a timeline that shows where tracking exists and the big moments are, and both kick-offs (brief §4.3). */
export function Scrubber({ manifest, hud, onPlay, onPause, onSeek, onSpeed }: {
  manifest: PulseManifest;
  hud: PulseHud;
  onPlay: () => void;
  onPause: () => void;
  onSeek: (replayTimeS: number) => void;
  onSpeed: (speed: number) => void;
}) {
  const science = useView((v) => v.science);
  const [dragging, setDragging] = useState<number | null>(null);
  const fps = manifest.frameRateHz;
  const last = manifest.frameCount - 1;
  const position = dragging ?? hud.index;
  const commit = () => {
    if (dragging !== null) onSeek(dragging / fps);
    setDragging(null);
  };

  const timeline = (
    <div className="relative h-7">
      {/* Tracked stretches; the gaps are broadcast cut-aways (replays, close-ups) with no tracking. */}
      <div className="absolute inset-x-0 top-3 h-1 rounded bg-white/15" aria-hidden="true">
        <Marks manifest={manifest} />
        <div className="absolute inset-0" style={{ transform: `translateX(${(position / last) * 100}%)` }}><div className="absolute top-1/2 size-3.5 -translate-x-1/2 -translate-y-1/2 rounded-full bg-white shadow-[0_0_16px_4px_rgb(61_217_255/0.75)]" /></div>
      </div>
      <input
        type="range" min={0} max={last} step={fps} value={position}
        aria-label="Replay position"
        aria-valuetext={`${formatReplayTime(position, fps)} of ${formatReplayTime(last, fps)} playing time`}
        onChange={(e) => setDragging(Number(e.target.value))}
        onPointerUp={commit} onKeyUp={commit} onBlur={commit}
        className="absolute inset-0 h-full w-full cursor-pointer opacity-0"
      />
    </div>
  );

  return (
    <div className="px-4 pt-1 pb-4">
      {timeline}
      <div className="mt-1 flex flex-wrap items-center gap-3">
        <button type="button" onClick={hud.playing ? onPause : onPlay}
          className="btn min-w-24">
          {hud.playing ? "Pause" : hud.ended ? "Replay again" : "Play"}
        </button>
        <div className="flex gap-1" role="group" aria-label="Playback speed">
          {SPEEDS.map((s) => (
            <button key={s} type="button" aria-label={s === SLOW_MOTION ? "¼× slow motion" : undefined} onClick={() => onSpeed(s)} aria-pressed={hud.speed === s}
              className={`num min-h-9 min-w-9 rounded-full px-2 text-xs ${hud.speed === s ? "bg-white/15 text-text" : "text-muted hover:text-text"}`}>
              {s === SLOW_MOTION ? "¼" : s}×
            </button>
          ))}
        </div>
        <p className="num text-sm" aria-live="off">
          <span className="text-text">{formatClock(hud.clockS)}</span>
          <span className="ml-2 font-sans text-muted">{hud.period === 1 ? "1st half" : "2nd half"}</span>
        </p>
        <JumpTo manifest={manifest} onSeek={onSeek} />
        <p className="ml-auto text-xs text-text/70">{science ? "Gaps in the line = broadcast cut-aways without tracking" : "Dots on the line are the big moments"}</p>
      </div>
    </div>
  );
}

/** The fixed marks on the timeline: tracked stretches, half time and the big moments. They never change while the match plays. */
const Marks = memo(function Marks({ manifest }: { manifest: PulseManifest }) {
  const pct = (i: number) => `${(i / (manifest.frameCount - 1)) * 100}%`;
  return (
    <>
      {manifest.coverage.map((c) => (
        <div key={c.startIndex} className="absolute h-full bg-tracking/60" style={{ left: pct(c.startIndex), width: pct(c.endIndex - c.startIndex + 1) }} />
      ))}
      {manifest.periods.slice(1).map((p) => (
        <div key={p.period} className="absolute -top-1 h-3.5 w-px bg-text" style={{ left: pct(p.startIndex) }} />
      ))}
      {manifest.moments.map((m) => (
        <div key={`${m.kind}-${m.objectId}`} className="absolute -top-2 size-1.5 -translate-x-1/2 rounded-full" style={{ left: pct(m.peakIndex), background: kindOf(m).colour, boxShadow: `0 0 8px ${kindOf(m).colour}` }} />
      ))}
    </>
  );
});

/** Kick-off and the second half. */
function JumpTo({ manifest, onSeek }: { manifest: PulseManifest; onSeek: (replayTimeS: number) => void }) {
  return (
    <div className="flex gap-1" role="group" aria-label="Jump to">
      {manifest.events.map((e) => (
        <button key={e.kind} type="button" onClick={() => onSeek(e.index / manifest.frameRateHz)}
          className="min-h-9 rounded-full border border-white/12 bg-white/5 px-3.5 text-xs text-text/80 hover:bg-white/12 hover:text-text">{e.label}</button>
      ))}
    </div>
  );
}
