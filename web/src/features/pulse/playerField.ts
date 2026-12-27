import * as THREE from "three";
import type { PulseManifest } from "../../api/types";
import { TEAM_COLOUR, ZONE_COLOUR, lightning, speedZone, sprintBolt } from "./geometry";
import { TRAIL_S } from "./Pitch2D";
import type { PlayerPoint } from "./replayBuffer";
import type { PulseController } from "./usePulseStream";

// Everything that moves in the 3D replay: the players, their lights, numbers and trails, the sprint lightning and the
// ball. Each kind of thing is ONE object holding every player, so the graphics chip gets about eight orders a frame
// instead of a hundred and fifty. Pitch metres (x, y) map to three.js as (x, height, −y).

const MAX_TRAIL_POINTS = 64;
const TRAIL_HEIGHT_M = 0.12;
const TRAIL_WIDTH_M = { low: 0.34, hsr: 0.75, sprint: 1.05 };
const BOLT_POINTS = 32;
const BOLT_HEIGHT_M = 0.5;
const BOLT_AMPLITUDE_M = 0.8;
/** The lightning takes a new shape this often. */
const BOLT_FLICKER_MS = 70;
const FLASH_S = 0.45;
const OFF_CAMERA_OPACITY = 0.35;
const HALO_SIZE_M = 7.5;
const NUMBER_SIZE_M = 3;
/** Up close in a big moment: smaller numbers, and everyone but the player it is about steps back. */
const CLOSE_NUMBER_SCALE = 0.6;
const BYSTANDER_OPACITY = 0.45;
const NUMBER_HEIGHT_M = 3;
const BALL_RADIUS_M = 0.35;

/** Numbers per player in `place`: where they are on the grass, how visible, how large (0 hides them). */
const PLACE = 4;

export class PlayerField {
  readonly group = new THREE.Group();
  private readonly ids: number[];
  private readonly teamColours: THREE.Color[];
  private readonly zoneColours = { hsr: new THREE.Color(ZONE_COLOUR.hsr), sprint: new THREE.Color(ZONE_COLOUR.sprint) };
  /** Written once a frame and read by the discs, the lights and the numbers alike. */
  private readonly place: THREE.InstancedBufferAttribute;
  private readonly flashPlace: THREE.InstancedBufferAttribute;
  private readonly trails: THREE.Mesh;
  private readonly bolts: THREE.LineSegments;
  private readonly ring: THREE.Mesh;
  private readonly ball: THREE.Mesh;
  private readonly trailFrames: number;
  private readonly wasSprinting: boolean[];
  private readonly flashStartMs: number[];
  private readonly trail: PlayerPoint[] = [];
  private readonly numberScale = { value: 1 };

  constructor(private readonly manifest: PulseManifest) {
    const players = manifest.players;
    const count = players.length;
    this.ids = players.map((p) => p.objectId);
    this.teamColours = players.map((p) => new THREE.Color(TEAM_COLOUR[p.team === "Away" ? "Away" : "Home"]));
    this.trailFrames = TRAIL_S * manifest.frameRateHz;
    this.wasSprinting = players.map(() => false);
    this.flashStartMs = players.map(() => -Infinity);
    this.place = new THREE.InstancedBufferAttribute(new Float32Array(count * PLACE), PLACE).setUsage(THREE.DynamicDrawUsage);
    this.flashPlace = new THREE.InstancedBufferAttribute(new Float32Array(count * PLACE), PLACE).setUsage(THREE.DynamicDrawUsage);

    const tint = new THREE.InstancedBufferAttribute(new Float32Array(this.teamColours.flatMap((c) => [c.r, c.g, c.b])), 3);
    const volt = new THREE.Color(ZONE_COLOUR.sprint);
    const flashTint = new THREE.InstancedBufferAttribute(new Float32Array(players.flatMap(() => [volt.r, volt.g, volt.b])), 3);
    const cell = new THREE.InstancedBufferAttribute(new Float32Array(players.map((_, i) => i)), 1);

    const lights = many(new THREE.PlaneGeometry(HALO_SIZE_M, HALO_SIZE_M).rotateX(-Math.PI / 2).translate(0, 0.03, 0), count, { place: this.place, tint }, haloMaterial());
    const discs = many(new THREE.CylinderGeometry(0.85, 1.05, 0.8, 32).translate(0, 0.4, 0), count, { place: this.place, tint }, discMaterial());
    const numbers = many(new THREE.PlaneGeometry(1, 1), count, { place: this.place, cell }, numberMaterial(players.map((p) => String(p.shirtNumber)), this.numberScale));
    const flashes = many(new THREE.PlaneGeometry(1, 1), count, { place: this.flashPlace, tint: flashTint }, flashMaterial());

    this.trails = new THREE.Mesh(ribbonGeometry(count * (MAX_TRAIL_POINTS + 1)), new THREE.MeshBasicMaterial({
      vertexColors: true, transparent: true, depthWrite: false, side: THREE.DoubleSide, forceSinglePass: true, blending: THREE.AdditiveBlending,
    }));
    const boltGeometry = new THREE.BufferGeometry();
    boltGeometry.setAttribute("position", new THREE.BufferAttribute(new Float32Array(count * BOLT_POINTS * 2 * 3), 3).setUsage(THREE.DynamicDrawUsage));
    this.bolts = new THREE.LineSegments(boltGeometry, new THREE.LineBasicMaterial({ color: "#f4ffd0", transparent: true, opacity: 0.95 }));
    this.ring = new THREE.Mesh(new THREE.RingGeometry(1.45, 1.8, 40).rotateX(-Math.PI / 2).translate(0, 0.05, 0), new THREE.MeshBasicMaterial({ color: "#d4ff3a", side: THREE.DoubleSide }));
    this.ball = new THREE.Mesh(new THREE.SphereGeometry(BALL_RADIUS_M, 16, 12), new THREE.MeshBasicMaterial({ color: "#ffffff" }));

    // Drawn in this order, back to front: light on the grass, trails, players, lightning, numbers.
    [lights, this.trails, this.ring, discs, this.bolts, flashes, this.ball, numbers].forEach((thing, i) => {
      thing.renderOrder = i + 1;
      thing.frustumCulled = false;
      this.group.add(thing);
    });
  }

  /** @param close A big moment of the selected player is playing. */
  update(controller: PulseController, selectedId: number | null, reducedMotion: boolean, close: boolean) {
    const now = performance.now();
    this.numberScale.value += ((close ? CLOSE_NUMBER_SCALE : 1) - this.numberScale.value) * 0.08;
    const index = controller.frameIndex(now);
    const frame = controller.buffer.sample(index);
    const seed = reducedMotion ? 1 : Math.floor(now / BOLT_FLICKER_MS);
    let ribbonPoints = 0;
    let boltVertices = 0;
    this.ring.visible = false;

    for (let i = 0; i < this.ids.length; i++) {
      const id = this.ids[i]!;
      const p = frame?.players.get(id);
      if (!p) {
        this.place.setW(i, 0);
        this.flashPlace.setW(i, 0);
        continue;
      }
      this.place.setXYZW(i, p.x, -p.y, (p.detected ? 1 : OFF_CAMERA_OPACITY) * (close && id !== selectedId ? BYSTANDER_OPACITY : 1), 1);
      if (id === selectedId) {
        this.ring.visible = true;
        this.ring.position.set(p.x, 0, -p.y);
      }
      const trail = controller.buffer.trail(id, index, this.trailFrames, this.trail);
      ribbonPoints = this.drawTrail(trail, i, p.detected, ribbonPoints);

      // Sprint lightning: once a camera-seen sprint has lasted the sprint dwell (the same rule as the sprint meter), an
      // electric bolt along that stretch of trail and a short flash.
      const sprint = sprintBolt(trail, this.manifest.frameRateHz, this.manifest.thresholds);
      if (sprint) boltVertices = this.drawBolt(lightning(sprint.slice(-BOLT_POINTS), BOLT_AMPLITUDE_M, seed + id), boltVertices);
      if (sprint && !this.wasSprinting[i] && !reducedMotion) this.flashStartMs[i] = now;
      this.wasSprinting[i] = !!sprint;
      const age = (now - this.flashStartMs[i]!) / 1000 / FLASH_S;
      this.flashPlace.setXYZW(i, p.x, -p.y, 1 - age, age < 1 ? 3 + 9 * age : 0);
    }

    this.place.needsUpdate = true;
    this.flashPlace.needsUpdate = true;
    finish(this.trails.geometry, ribbonPoints * 2);
    this.trails.geometry.setDrawRange(0, Math.max(0, ribbonPoints - 1) * 6);
    finish(this.bolts.geometry, boltVertices);
    this.bolts.geometry.setDrawRange(0, boltVertices);
    this.bolts.visible = boltVertices > 0;
    this.ball.visible = !!frame?.ball;
    if (frame?.ball) this.ball.position.set(frame.ball.x, BALL_RADIUS_M + frame.ball.z, -frame.ball.y);
  }

  /**
   * One player's trail as a flat ribbon that widens with the speed zone and fades towards the tail. All trails share one
   * long ribbon: each starts invisible (its tail) and ends with an extra invisible point, so nothing shows in between.
   */
  private drawTrail(trail: PlayerPoint[], player: number, detected: boolean, start: number): number {
    const positions = this.trails.geometry.getAttribute("position").array as Float32Array;
    const colours = this.trails.geometry.getAttribute("color").array as Float32Array;
    const first = Math.max(0, trail.length - MAX_TRAIL_POINTS);
    const length = trail.length - first;
    let point = start;
    for (let k = 0; k <= length && length > 1; k++) {
      const at = first + Math.min(k, length - 1);
      const q = trail[at]!;
      const before = trail[Math.max(first, at - 1)]!;
      const after = trail[Math.min(trail.length - 1, at + 1)]!;
      const zone = speedZone(q.speed, this.manifest.thresholds);
      const share = k / length;
      const metres = Math.hypot(after.x - before.x, after.y - before.y) || 1;
      const half = (TRAIL_WIDTH_M[zone] * (0.25 + 0.75 * share)) / 2;
      const nx = (-(after.y - before.y) / metres) * half;
      const ny = ((after.x - before.x) / metres) * half;
      const colour = zone === "low" ? this.teamColours[player]! : this.zoneColours[zone];
      const alpha = k === length ? 0 : Math.pow(share, 1.6) * (detected ? 0.95 : 0.3);
      for (let side = 0; side < 2; side++) {
        const sign = side === 0 ? 1 : -1;
        const v = (point * 2 + side) * 3;
        const c = (point * 2 + side) * 4;
        positions[v] = q.x + nx * sign;
        positions[v + 1] = TRAIL_HEIGHT_M;
        positions[v + 2] = -(q.y + ny * sign);
        colours[c] = colour.r;
        colours[c + 1] = colour.g;
        colours[c + 2] = colour.b;
        colours[c + 3] = alpha;
      }
      point++;
    }
    return point;
  }

  private drawBolt(bolt: { x: number; y: number }[], start: number): number {
    const positions = this.bolts.geometry.getAttribute("position") as THREE.BufferAttribute;
    let vertex = start;
    for (let k = 1; k < bolt.length; k++) {
      positions.setXYZ(vertex++, bolt[k - 1]!.x, BOLT_HEIGHT_M, -bolt[k - 1]!.y);
      positions.setXYZ(vertex++, bolt[k]!.x, BOLT_HEIGHT_M, -bolt[k]!.y);
    }
    return vertex;
  }

  dispose() {
    for (const thing of this.group.children as THREE.Mesh<THREE.BufferGeometry, THREE.Material>[]) {
      thing.geometry.dispose();
      if (thing.material instanceof THREE.ShaderMaterial) (thing.material.uniforms.map?.value as THREE.Texture | undefined)?.dispose();
      thing.material.dispose();
    }
  }
}

/** One shape drawn once per player in a single order to the graphics chip, with some numbers of its own for each. */
function many(shape: THREE.BufferGeometry, count: number, perPlayer: Record<string, THREE.InstancedBufferAttribute>, material: THREE.Material): THREE.Mesh {
  const geometry = new THREE.InstancedBufferGeometry();
  geometry.setIndex(shape.getIndex());
  for (const name of ["position", "normal", "uv"]) geometry.setAttribute(name, shape.getAttribute(name));
  for (const [name, attribute] of Object.entries(perPlayer)) geometry.setAttribute(name, attribute);
  geometry.instanceCount = count;
  return new THREE.Mesh(geometry, material);
}

/** A strip of two edge points per trail position and two triangles between neighbours. */
function ribbonGeometry(points: number): THREE.BufferGeometry {
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute("position", new THREE.BufferAttribute(new Float32Array(points * 2 * 3), 3).setUsage(THREE.DynamicDrawUsage));
  geometry.setAttribute("color", new THREE.BufferAttribute(new Float32Array(points * 2 * 4), 4).setUsage(THREE.DynamicDrawUsage));
  geometry.setIndex(Array.from({ length: points - 1 }, (_, k) => [k * 2, k * 2 + 1, k * 2 + 2, k * 2 + 1, k * 2 + 3, k * 2 + 2]).flat());
  return geometry;
}

/** Sends only the vertices written this frame to the graphics chip. */
function finish(geometry: THREE.BufferGeometry, vertices: number) {
  for (const name of ["position", "color"]) {
    const attribute = geometry.getAttribute(name) as THREE.BufferAttribute | undefined;
    if (!attribute || vertices === 0) continue;
    attribute.clearUpdateRanges();
    attribute.addUpdateRange(0, vertices * attribute.itemSize);
    attribute.needsUpdate = true;
  }
}

// ---------------------------------------------------------------- shaders: small programs that run on the graphics chip
// Each reads `place` (x, z, opacity, size) and puts one player's copy of the shape there. The two includes at the end
// give the same tone and colour space as three.js's own materials; three.js only reads them at the start of a line.

const FINISH = "\n#include <tonemapping_fragment>\n#include <colorspace_fragment>\n";

/** The player: a disc lit from above, so its edge reads against the grass. */
const discMaterial = () => new THREE.ShaderMaterial({
  transparent: true,
  vertexShader: `
    attribute vec4 place; attribute vec3 tint; varying vec4 vColour;
    void main() {
      float light = 0.75 + 0.55 * max(dot(normal, normalize(vec3(0.3, 0.9, 0.4))), 0.0);
      vColour = vec4(tint * light, place.z);
      gl_Position = projectionMatrix * viewMatrix * vec4(position * place.w + vec3(place.x, 0.0, place.y), 1.0);
    }`,
  fragmentShader: `varying vec4 vColour; void main() { gl_FragColor = vColour; ${FINISH} }`,
});

const GLOW = "float glow(vec2 uv) { float d = min(1.0, length(uv - 0.5) * 2.0); return d < 0.35 ? mix(1.0, 0.45, d / 0.35) : 0.45 * (1.0 - (d - 0.35) / 0.65); }";

/** The player's light on the grass. */
const haloMaterial = () => new THREE.ShaderMaterial({
  transparent: true, depthWrite: false, blending: THREE.AdditiveBlending,
  vertexShader: `
    attribute vec4 place; attribute vec3 tint; varying vec4 vColour; varying vec2 vUv;
    void main() {
      vUv = uv; vColour = vec4(tint, 0.42 * place.z);
      gl_Position = projectionMatrix * viewMatrix * vec4(position * place.w + vec3(place.x, 0.0, place.y), 1.0);
    }`,
  fragmentShader: `varying vec4 vColour; varying vec2 vUv; ${GLOW} void main() { gl_FragColor = vec4(vColour.rgb, vColour.a * glow(vUv)); ${FINISH} }`,
});

/** The short flash when a sprint starts. Always faces the camera. */
const flashMaterial = () => new THREE.ShaderMaterial({
  transparent: true, depthWrite: false, blending: THREE.AdditiveBlending,
  vertexShader: `
    attribute vec4 place; attribute vec3 tint; varying vec4 vColour; varying vec2 vUv;
    void main() {
      vUv = uv; vColour = vec4(tint, place.z);
      vec4 centre = viewMatrix * vec4(place.x, 1.0, place.y, 1.0);
      centre.xy += position.xy * place.w;
      gl_Position = projectionMatrix * centre;
    }`,
  fragmentShader: `varying vec4 vColour; varying vec2 vUv; ${GLOW} void main() { gl_FragColor = vec4(vColour.rgb, vColour.a * glow(vUv)); ${FINISH} }`,
});

const ATLAS_COLUMNS = 8;
const ATLAS_CELL_PX = 64;

/** Shirt numbers, all painted on one picture; each player shows their own cell of it. Always face the camera. */
function numberMaterial(labels: string[], scale: { value: number }): THREE.ShaderMaterial {
  const rows = Math.ceil(labels.length / ATLAS_COLUMNS);
  const canvas = document.createElement("canvas");
  canvas.width = ATLAS_COLUMNS * ATLAS_CELL_PX;
  canvas.height = rows * ATLAS_CELL_PX;
  const ctx = canvas.getContext("2d");
  if (ctx) {
    ctx.font = "700 34px 'Geist Mono', monospace";
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.lineWidth = 6;
    ctx.strokeStyle = "#07090b";
    ctx.fillStyle = "#e8edf2";
    labels.forEach((label, i) => {
      const x = ((i % ATLAS_COLUMNS) + 0.5) * ATLAS_CELL_PX;
      const y = (Math.floor(i / ATLAS_COLUMNS) + 0.53) * ATLAS_CELL_PX;
      ctx.strokeText(label, x, y);
      ctx.fillText(label, x, y);
    });
  }
  const map = new THREE.CanvasTexture(canvas);
  map.colorSpace = THREE.SRGBColorSpace;
  return new THREE.ShaderMaterial({
    transparent: true, depthWrite: false,
    uniforms: { map: { value: map }, cells: { value: new THREE.Vector2(ATLAS_COLUMNS, rows) }, scale },
    vertexShader: `
      attribute vec4 place; attribute float cell; uniform vec2 cells; uniform float scale; varying vec2 vUv; varying float vOpacity;
      void main() {
        vUv = (vec2(mod(cell, cells.x), cells.y - 1.0 - floor(cell / cells.x)) + uv) / cells;
        vOpacity = place.z;
        vec4 centre = viewMatrix * vec4(place.x, ${NUMBER_HEIGHT_M.toFixed(1)}, place.y, 1.0);
        centre.xy += position.xy * ${NUMBER_SIZE_M.toFixed(1)} * scale * place.w;
        gl_Position = projectionMatrix * centre;
      }`,
    fragmentShader: `uniform sampler2D map; varying vec2 vUv; varying float vOpacity; void main() { vec4 ink = texture2D(map, vUv); gl_FragColor = vec4(ink.rgb, ink.a * vOpacity); ${FINISH} }`,
  });
}
