import { useEffect, useRef } from "react";
import type { PulseManifest, PulsePlayer } from "../../api/types";
import { InfoChip } from "../../ui/InfoDrawer";
import { ZoneBars } from "../../ui/ZoneBars";
import { fmt } from "../../ui/format";
import { KMH_PER_MS } from "./geometry";
import { ZONES, pulseRanges, zoneMetres, zoneOf } from "./zones";
import type { PulseController } from "./usePulseStream";
import type { PulseMeter } from "./types";

/** Seconds of the match on the speed line, and the top of its scale. */
const LINE_S = 20;
const LINE_MAX_KMH = 36;
const LABEL_PX = 34;

/** The player's speed over the last seconds, drawn as it happens and coloured by zone. It breaks where the TV cut away. */
function SpeedLine({ manifest, controller, objectId }: { manifest: PulseManifest; controller: PulseController; objectId: number }) {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  useEffect(() => {
    const canvas = canvasRef.current;
    const ctx = canvas?.getContext("2d");
    if (!canvas || !ctx) return;
    const t = manifest.thresholds;
    const frames = LINE_S * manifest.frameRateHz;
    const trail: ReturnType<PulseController["buffer"]["trail"]> = [];
    let frame = 0;
    const draw = (now: number) => {
      frame = requestAnimationFrame(draw);
      const dpr = window.devicePixelRatio || 1;
      const { clientWidth: width, clientHeight: height } = canvas;
      if (canvas.width !== Math.round(width * dpr) || canvas.height !== Math.round(height * dpr)) {
        canvas.width = Math.round(width * dpr);
        canvas.height = Math.round(height * dpr);
      }
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      ctx.clearRect(0, 0, width, height);
      const right = width - LABEL_PX;
      const y = (ms: number) => 6 + (height - 12) * (1 - Math.min(1, (ms * KMH_PER_MS) / LINE_MAX_KMH));

      ctx.font = "11px 'Geist Mono', monospace";
      ctx.lineWidth = 1;
      for (const limit of [0, t.hsrThresholdMs, t.sprintThresholdMs]) {
        ctx.strokeStyle = "rgba(232, 237, 242, 0.16)";
        ctx.beginPath();
        ctx.moveTo(0, y(limit));
        ctx.lineTo(right, y(limit));
        ctx.stroke();
        ctx.fillStyle = "#8a96a3";
        ctx.fillText(String(Math.round(limit * KMH_PER_MS)), right + 8, y(limit) + 4);
      }

      controller.buffer.trail(objectId, controller.frameIndex(now), frames, trail);
      const step = right / frames;
      ctx.lineWidth = 2.5;
      ctx.lineCap = "round";
      for (let i = 1; i < trail.length; i++) {
        const a = trail[i - 1]!, b = trail[i]!;
        if (a.speed === null || b.speed === null) continue;
        ctx.strokeStyle = ZONES[zoneOf(b.speed, t)]!.colour;
        ctx.globalAlpha = b.detected ? 1 : 0.4;
        ctx.beginPath();
        ctx.moveTo(right - (trail.length - i) * step, y(a.speed));
        ctx.lineTo(right - (trail.length - 1 - i) * step, y(b.speed));
        ctx.stroke();
      }
      ctx.globalAlpha = 1;
      const head = trail.at(-1);
      if (head?.speed != null) {
        ctx.fillStyle = "#ffffff";
        ctx.beginPath();
        ctx.arc(right, y(head.speed), 4, 0, Math.PI * 2);
        ctx.fill();
      }
    };
    frame = requestAnimationFrame(draw);
    return () => cancelAnimationFrame(frame);
  }, [manifest, controller, objectId]);
  return <canvas ref={canvasRef} className="mt-3 h-36 w-full md:h-44" aria-hidden="true" />;
}

/** What one player's body has done so far: distance, the five speed zones, bursts and hard stops, and their speed as it happens. */
export function Effort({ manifest, controller, player, meter }: { manifest: PulseManifest; controller: PulseController; player: PulsePlayer; meter: PulseMeter | null }) {
  const t = manifest.thresholds;
  const ranges = pulseRanges(t);
  const metres = meter ? zoneMetres(meter) : ZONES.map(() => 0);
  const counts: [string, string][] = [
    ["Bursts", meter ? fmt(meter.accels) : "–"],
    ["Hard stops", meter ? fmt(meter.decels) : "–"],
    ["Sprints", meter ? fmt(meter.sprintEfforts) : "–"],
    ["Top speed", meter?.peakSpeedMs == null ? "–" : fmt(meter.peakSpeedMs * KMH_PER_MS, 1)],
  ];
  return (
    <section aria-labelledby="effort" className="glass grid gap-x-12 gap-y-8 rounded-3xl p-5 md:p-8 lg:grid-cols-2">
      <div>
        <h2 id="effort" className="text-muted"><span className="num mr-2">{player.shirtNumber}</span><span className="text-text">{player.displayName}</span> so far</h2>
        <p className="display mt-2 text-7xl leading-[0.9] font-extrabold tabular-nums md:text-8xl">
          {meter ? fmt(meter.distanceM / 1000, 2) : "–"}<span className="ml-2 text-2xl font-semibold text-muted">km</span>
        </p>
        <dl className="mt-6 grid grid-cols-2 gap-x-6 gap-y-4 sm:grid-cols-4">
          {counts.map(([label, value]) => <div key={label}><dt className="text-sm text-muted">{label}</dt><dd className="display mt-1 text-4xl leading-none font-semibold tabular-nums">{value}</dd></div>)}
        </dl>
        <p className="mt-4 text-sm text-muted">
          Counted only while the TV showed the match, so totals are below a full match. Bursts, hard stops and sprints include estimated positions, so they're rough. Top speed is camera only. <InfoChip metricKey="live-meters" />
        </p>
      </div>
      <div>
        <h3 className="mb-3 flex items-center gap-1 px-3 text-muted">Distance by speed <InfoChip metricKey="speed-zones" /></h3>
        <ZoneBars lit={meter?.onPitch && meter.speedMs !== null ? zoneOf(meter.speedMs, t) : null}
          rows={ZONES.map((z, i) => ({ label: z.label, colour: z.colour, range: ranges[i]!, metres: metres[i]! }))} />
        <p className="mt-4 px-3 text-sm text-muted">
          {meter && meter.distanceM > 0 && `About ${fmt((meter.estimatedDistanceM / meter.distanceM) * 100)}% of this distance was out of the TV picture and is estimated. `}
          More isn't better by itself: how the metres split depends on the position they play.
        </p>
      </div>
      <div className="lg:col-span-2">
        <h3 className="text-sm text-muted">Speed, last {LINE_S} seconds (km/h)</h3>
        <SpeedLine manifest={manifest} controller={controller} objectId={player.objectId} />
      </div>
    </section>
  );
}
