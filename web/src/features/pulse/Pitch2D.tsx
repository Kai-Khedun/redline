import { useEffect, useRef } from "react";
import type { PulseHeatmap, PulseManifest } from "../../api/types";
import { TEAM_COLOUR, ZONE_COLOUR, lightning, nearest, pitchMarkings, speedZone, sprintBolt, teamShape } from "./geometry";
import { lightAge, momentAt } from "./momentLight";
import { kindOf } from "./reel";
import type { PlayerPoint } from "./replayBuffer";
import type { PulseController } from "./usePulseStream";

/** Seconds of match time shown in each trail. */
export const TRAIL_S = 3;

export interface Overlays {
  shape: boolean;
  heatmap: boolean;
  nearest: boolean;
}

interface Props {
  manifest: PulseManifest;
  controller: PulseController;
  selectedId: number | null;
  onSelect: (objectId: number) => void;
  overlays: Overlays;
  heatmap: PulseHeatmap | undefined;
  reducedMotion: boolean;
}

const MARGIN_PX = 18;

/** 2D tactical top-down view on a canvas: trails, sprint lightning and the overlays (brief §4.3). */
export function Pitch2D({ manifest, controller, selectedId, onSelect, overlays, heatmap, reducedMotion }: Props) {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const latest = useRef({ selectedId, overlays, heatmap, reducedMotion });
  const hits = useRef<{ id: number; x: number; y: number }[]>([]);

  useEffect(() => {
    latest.current = { selectedId, overlays, heatmap, reducedMotion };
  }, [selectedId, overlays, heatmap, reducedMotion]);

  useEffect(() => {
    const canvas = canvasRef.current;
    const ctx = canvas?.getContext("2d");
    if (!canvas || !ctx) return;
    const L = manifest.pitchLengthM;
    const W = manifest.pitchWidthM;
    const markings = pitchMarkings(L, W);
    const players = new Map(manifest.players.map((p) => [p.objectId, p]));
    const trailFrames = TRAIL_S * manifest.frameRateHz;
    const t = manifest.thresholds;
    let frame = 0;

    const draw = (now: number) => {
      frame = requestAnimationFrame(draw);
      const { selectedId: selected, overlays: show, heatmap: heat, reducedMotion: reduced } = latest.current;
      const dpr = window.devicePixelRatio || 1;
      const width = canvas.clientWidth;
      const height = canvas.clientHeight;
      if (canvas.width !== Math.round(width * dpr) || canvas.height !== Math.round(height * dpr)) {
        canvas.width = Math.round(width * dpr);
        canvas.height = Math.round(height * dpr);
      }
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      const s = Math.min((width - 2 * MARGIN_PX) / L, (height - 2 * MARGIN_PX) / W);
      const cx = width / 2;
      const cy = height / 2;
      const X = (x: number) => cx + x * s;
      const Y = (y: number) => cy - y * s;

      ctx.clearRect(0, 0, width, height);
      ctx.fillStyle = "#0b1310";
      ctx.fillRect(X(-L / 2), Y(W / 2), L * s, W * s);

      // Heatmap of the selected player (whole replay, tracked time).
      if (show.heatmap && heat) {
        const max = Math.max(...heat.secondsPerCell, 1);
        for (let r = 0; r < heat.rows; r++) {
          for (let c = 0; c < heat.columns; c++) {
            const v = heat.secondsPerCell[r * heat.columns + c] ?? 0;
            if (v <= 0) continue;
            ctx.fillStyle = `rgba(61, 217, 255, ${(0.08 + 0.6 * (v / max)).toFixed(3)})`;
            const x0 = -L / 2 + c * heat.cellSizeM;
            const y0 = -W / 2 + r * heat.cellSizeM;
            ctx.fillRect(X(x0), Y(y0 + heat.cellSizeM), heat.cellSizeM * s, heat.cellSizeM * s);
          }
        }
      }

      ctx.strokeStyle = "rgba(232, 237, 242, 0.28)";
      ctx.lineWidth = 1;
      for (const line of markings) {
        ctx.beginPath();
        line.forEach(([x, y], i) => (i === 0 ? ctx.moveTo(X(x), Y(y)) : ctx.lineTo(X(x), Y(y))));
        ctx.stroke();
      }

      const index = controller.frameIndex(now);
      const state = controller.buffer.sample(index);
      if (!state) return;
      const on = [...state.players.entries()].map(([id, p]) => ({ id, ...p, info: players.get(id) }));

      // Team shape: convex hull of the outfield players.
      for (const team of show.shape ? (["Home", "Away"] as const) : []) {
        const shape = teamShape(on.filter((p) => p.info?.team === team && p.info.role !== "GK").map((p) => [p.x, p.y] as [number, number]));
        if (shape) {
          ctx.beginPath();
          shape.hull.forEach(([x, y], i) => (i === 0 ? ctx.moveTo(X(x), Y(y)) : ctx.lineTo(X(x), Y(y))));
          ctx.closePath();
          ctx.fillStyle = team === "Home" ? "rgba(61, 217, 255, 0.08)" : "rgba(232, 237, 242, 0.06)";
          ctx.strokeStyle = team === "Home" ? "rgba(61, 217, 255, 0.5)" : "rgba(232, 237, 242, 0.4)";
          ctx.fill();
          ctx.stroke();
        }
      }

      // Trails, coloured by speed zone; sprints turn electric.
      const seed = reduced ? 1 : Math.floor(now / 70);
      for (const p of on) {
        const trail = controller.buffer.trail(p.id, index, trailFrames);
        const base = TEAM_COLOUR[p.info?.team === "Away" ? "Away" : "Home"];
        trail.forEach((b, k) => {
          const a = trail[k - 1];
          if (!a) return;
          const zone = speedZone(b.speed, t);
          ctx.strokeStyle = zone === "low" ? base : ZONE_COLOUR[zone];
          ctx.globalAlpha = (k / trail.length) * (p.detected ? 0.8 : 0.3);
          ctx.lineWidth = zone === "low" ? 1.5 : 2.5;
          ctx.beginPath();
          ctx.moveTo(X(a.x), Y(a.y));
          ctx.lineTo(X(b.x), Y(b.y));
          ctx.stroke();
        });
        const sprint = sprintBolt(trail, manifest.frameRateHz, t);
        if (sprint) {
          const bolt = lightning(sprint, 0.9, seed + p.id);
          ctx.strokeStyle = "#f4ffd0";
          ctx.globalAlpha = 0.9;
          ctx.lineWidth = 1.2;
          ctx.beginPath();
          bolt.forEach((b, i) => (i === 0 ? ctx.moveTo(X(b.x), Y(b.y)) : ctx.lineTo(X(b.x), Y(b.y))));
          ctx.stroke();
        }
        ctx.globalAlpha = 1;
      }

      // The light where a big moment happens: two rings that race out and fade.
      const moment = momentAt(manifest.moments, index, manifest.frameRateHz);
      if (moment) {
        const age = lightAge(moment, index, manifest.frameRateHz);
        const front = reduced ? 0.45 : 1 - Math.pow(1 - age, 3);
        ctx.strokeStyle = kindOf(moment).colour;
        for (const share of [1, 0.6]) {
          ctx.globalAlpha = (1 - age) * share;
          ctx.lineWidth = 3 * share;
          ctx.beginPath();
          ctx.arc(X(moment.x), Y(moment.y), 9 * front * share * s, 0, Math.PI * 2);
          ctx.stroke();
        }
        ctx.globalAlpha = 1;
      }

      // Distance to the nearest opponent for the selected player.
      const me = on.find((p) => p.id === selected);
      if (me && show.nearest) {
        const result = nearest(me, on.filter((p) => p.info && me.info && p.info.team !== me.info.team));
        if (result) {
          ctx.setLineDash([4, 4]);
          ctx.strokeStyle = "#d4ff3a";
          ctx.beginPath();
          ctx.moveTo(X(me.x), Y(me.y));
          ctx.lineTo(X(result.item.x), Y(result.item.y));
          ctx.stroke();
          ctx.setLineDash([]);
          ctx.fillStyle = "#d4ff3a";
          ctx.font = "11px 'Geist Mono', monospace";
          ctx.fillText(`${result.distanceM.toFixed(1)} m`, X((me.x + result.item.x) / 2) + 4, Y((me.y + result.item.y) / 2) - 4);
        }
      }

      // Players: team colour, shirt number; extrapolated (off camera) players are faded with a dashed ring.
      const radius = Math.max(6, 1.1 * s);
      hits.current = [];
      for (const p of on) {
        const team = p.info?.team === "Away" ? "Away" : "Home";
        drawPlayer(ctx, X(p.x), Y(p.y), radius, TEAM_COLOUR[team], p, p.info?.shirtNumber ?? 0, p.id === selected);
        hits.current.push({ id: p.id, x: X(p.x), y: Y(p.y) });
      }
      if (state.ball) {
        ctx.fillStyle = state.ball.detected ? "#ffffff" : "rgba(255,255,255,0.4)";
        ctx.beginPath();
        ctx.arc(X(state.ball.x), Y(state.ball.y), Math.max(3, 0.45 * s) + state.ball.z * 0.6, 0, Math.PI * 2);
        ctx.fill();
      }
    };
    frame = requestAnimationFrame(draw);
    return () => cancelAnimationFrame(frame);
  }, [manifest, controller]);

  const onClick = (e: React.MouseEvent<HTMLCanvasElement>) => {
    const rect = e.currentTarget.getBoundingClientRect();
    const x = e.clientX - rect.left;
    const y = e.clientY - rect.top;
    const hit = nearest({ x, y }, hits.current);
    if (hit && hit.distanceM < 16) onSelect(hit.item.id);
  };

  return (
    <canvas
      ref={canvasRef}
      onClick={onClick}
      className="h-full w-full cursor-pointer"
      role="img"
      aria-label={`2D replay of ${manifest.homeTeam} against ${manifest.awayTeam}. The meters table lists every player's values.`}
    />
  );
}

function drawPlayer(ctx: CanvasRenderingContext2D, x: number, y: number, r: number, colour: string, p: PlayerPoint, shirt: number, selected: boolean) {
  ctx.globalAlpha = p.detected ? 1 : 0.4;
  ctx.fillStyle = colour;
  ctx.beginPath();
  ctx.arc(x, y, r, 0, Math.PI * 2);
  ctx.fill();
  if (!p.detected) {
    ctx.setLineDash([2, 2]);
    ctx.strokeStyle = colour;
    ctx.beginPath();
    ctx.arc(x, y, r + 2, 0, Math.PI * 2);
    ctx.stroke();
    ctx.setLineDash([]);
  }
  ctx.globalAlpha = 1;
  ctx.fillStyle = "#07090b";
  ctx.font = `600 ${Math.round(r * 1.05)}px 'Geist Mono', monospace`;
  ctx.textAlign = "center";
  ctx.textBaseline = "middle";
  ctx.fillText(String(shirt), x, y + 0.5);
  ctx.textAlign = "start";
  ctx.textBaseline = "alphabetic";
  if (selected) {
    ctx.strokeStyle = "#d4ff3a";
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.arc(x, y, r + 4, 0, Math.PI * 2);
    ctx.stroke();
    ctx.lineWidth = 1;
  }
}
