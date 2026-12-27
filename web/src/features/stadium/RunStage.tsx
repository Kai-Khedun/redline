import { OrbitControls } from "@react-three/drei";
import { Canvas, useFrame } from "@react-three/fiber";
import { useEffect, useMemo, useRef, useState, type ComponentRef } from "react";
import * as THREE from "three";
import { KeepSmooth, MovePicture, PitchModel, Stadium, WarmUp, createRenderer, glowTexture, labelTexture, stepBack, usePixelRatio } from "./StadiumScene";
import { place, type Fit, type Track } from "./track";

/** The seat in the stand for a picture 2.25 times as wide as it is tall; narrower screens sit further back (see `seat`). */
const HOME = new THREE.Vector3(0, 60, 92);
const HOME_ASPECT = 2.25;
const MAX_BACK = 2.1;
const FROM = new THREE.Vector3(-90, 80, 190);
const FLY_S = 2.8;
const FOLLOW_M = 46;
/** Dots and names keep their size up to this far away, then grow with distance. */
const CLOSE_M = 60;
const MAX_ZOOM_UP = 2.6;
const RIBBON_POINTS = 1200;
const RIBBON_M = 0.55;
const HSR_KMH = 19.8;
const SPRINT_KMH = 25.2;

/** What the stage reads on every frame. The page changes it; nothing re-renders while the dots move. */
export interface StageModel {
  tracks: Map<number, Track>;
  /** Where in a track's own time we are now. */
  timeOf: (track: Track) => number;
  fit: Fit;
  /** The followed runner, or null for the whole pitch. */
  followId: number | null;
}

/** Runners as dots of light in the stadium, each drawing its route behind it. */
export default function RunStage({ model, label, reducedMotion, up = 0, left = 0 }: {
  model: StageModel; label: string; reducedMotion: boolean;
  /** Room for what floats over the picture: moves the pitch up or left by this share. */
  up?: number; left?: number;
}) {
  const [ready, setReady] = useState(false);
  const { dpr, slowFrameS, lower } = usePixelRatio();
  return (
    <div className="h-full w-full" role="img" aria-label={label}>
      <Canvas frameloop={ready ? "always" : "never"} camera={{ position: reducedMotion ? HOME : FROM, fov: 34, near: 0.5, far: 900 }} dpr={dpr} gl={createRenderer}>
        <color attach="background" args={["#05070a"]} />
        <fog attach="fog" args={["#05070a", 190, 460]} />
        <PitchModel lengthM={105} widthM={68} />
        {ready && <Stadium />}
        <Runners model={model} />
        <MovePicture up={up} left={left} />
        <Rig model={model} reducedMotion={reducedMotion} left={left} />
        <KeepSmooth slowFrameS={slowFrameS} onSlow={lower} />
        <WarmUp onReady={() => setReady(true)} />
      </Canvas>
    </div>
  );
}

function Runners({ model }: { model: StageModel }) {
  const group = useRef<THREE.Group>(null);
  const crew = useMemo(() => new Crew(), []);
  useEffect(() => () => crew.dispose(), [crew]);
  useFrame(({ camera }) => {
    if (group.current) crew.update(group.current, model, camera.position);
  });
  return <group ref={group} />;
}

/** The three.js objects behind the dots, made and removed as runners come and go. */
class Crew {
  private readonly glow = glowTexture();
  private readonly dots = new Map<number, Dot>();

  update(group: THREE.Group, model: StageModel, eye: THREE.Vector3) {
    for (const [id, dot] of this.dots) {
      if (!model.tracks.has(id)) {
        group.remove(dot.root, dot.ribbon);
        dot.dispose();
        this.dots.delete(id);
      }
    }
    for (const track of model.tracks.values()) {
      let dot = this.dots.get(track.id);
      if (!dot) {
        dot = new Dot(track, this.glow);
        this.dots.set(track.id, dot);
        group.add(dot.root, dot.ribbon);
      }
      dot.update(track, model.timeOf(track), model.fit, eye, model.tracks.size > CROWD);
    }
  }

  dispose() {
    this.dots.forEach((d) => d.dispose());
    this.glow.dispose();
  }
}

/** With more dots than this their glows would melt into one white patch, so they shine less. */
const CROWD = 4;

class Dot {
  readonly root = new THREE.Group();
  readonly ribbon: THREE.Mesh;
  private readonly colour: THREE.Color;
  private readonly fast = new THREE.Color("#ffb020");
  private readonly sprint = new THREE.Color("#d4ff3a");
  private readonly ring: THREE.Mesh;
  private readonly shine: THREE.Sprite;
  /** The dot, its glow and its name: drawn larger from far away so they stay readable. */
  private readonly lights = new THREE.Group();
  private readonly things: { dispose: () => void }[] = [];

  constructor(track: Track, glow: THREE.Texture) {
    this.colour = new THREE.Color(track.colour);
    const keep = <T extends { dispose: () => void }>(thing: T) => { this.things.push(thing); return thing; };
    const orb = new THREE.Mesh(keep(new THREE.SphereGeometry(0.95, 24, 16)), keep(new THREE.MeshBasicMaterial({ color: this.colour, fog: false })));
    orb.position.y = 1;
    const shine = this.shine = new THREE.Sprite(keep(new THREE.SpriteMaterial({ map: glow, color: this.colour, transparent: true, opacity: 0.9, depthWrite: false, depthTest: false, fog: false, blending: THREE.AdditiveBlending })));
    shine.position.y = 1;
    const label = keep(labelTexture(track.name.slice(0, 14)));
    const name = new THREE.Sprite(keep(new THREE.SpriteMaterial({ map: label, transparent: true, depthWrite: false, depthTest: false, fog: false })));
    const wide = label.image.width / label.image.height; // a shirt number's picture is square, a name's is four times as wide
    name.scale.set(3 * wide, 3, 1);
    name.position.y = wide > 1 ? 4.4 : 3.2;
    // How unsure the device is of its own position: a ring of that radius.
    this.ring = new THREE.Mesh(keep(new THREE.RingGeometry(0.9, 1, 64)), keep(new THREE.MeshBasicMaterial({ color: this.colour, transparent: true, opacity: 0.55, side: THREE.DoubleSide, depthWrite: false, fog: false })));
    const inside = new THREE.Mesh(keep(new THREE.CircleGeometry(0.9, 48)), keep(new THREE.MeshBasicMaterial({ color: this.colour, transparent: true, opacity: 0.1, side: THREE.DoubleSide, depthWrite: false, fog: false })));
    this.ring.add(inside);
    this.ring.rotation.x = -Math.PI / 2;
    this.ring.position.y = 0.06;
    // The grass is partly see-through, so three.js would sort it over these: draw them after it, in this order.
    [this.ring, inside, shine, orb, name].forEach((thing, i) => { thing.renderOrder = 10 + i; });
    this.lights.add(orb, shine, name);
    this.root.add(this.lights, this.ring);

    const geometry = keep(new THREE.BufferGeometry());
    geometry.setAttribute("position", new THREE.BufferAttribute(new Float32Array(RIBBON_POINTS * 6), 3));
    geometry.setAttribute("color", new THREE.BufferAttribute(new Float32Array(RIBBON_POINTS * 8), 4));
    geometry.setIndex(Array.from({ length: RIBBON_POINTS - 1 }, (_, k) => [k * 2, k * 2 + 1, k * 2 + 2, k * 2 + 1, k * 2 + 3, k * 2 + 2]).flat());
    this.ribbon = new THREE.Mesh(geometry, keep(new THREE.MeshBasicMaterial({ vertexColors: true, transparent: true, depthWrite: false, side: THREE.DoubleSide, blending: THREE.AdditiveBlending })));
    this.ribbon.frustumCulled = false;
    this.ribbon.renderOrder = 9;
  }

  update(track: Track, time: number, fit: Fit, eye: THREE.Vector3, crowded: boolean) {
    const now = track.at(time);
    this.root.visible = this.ribbon.visible = !!now;
    if (!now) return;
    const [x, y] = place(fit, now.x, now.y);
    this.root.position.set(x, 0, -y);
    this.lights.scale.setScalar(Math.min(MAX_ZOOM_UP, Math.max(1, eye.distanceTo(this.root.position) / CLOSE_M)));
    this.shine.scale.setScalar(crowded ? 5 : 11);
    this.shine.material.opacity = crowded ? 0.3 : 0.9;
    this.ring.visible = track.accuracyM !== null;
    this.ring.scale.setScalar(Math.max(1.4, (track.accuracyM ?? 0) * fit.scale));

    // The route so far. Long runs are thinned so the whole line always fits the ribbon.
    const every = Math.max(1, Math.ceil((now.index + 2) / (RIBBON_POINTS - 1)));
    const line: { x: number; y: number; kmh: number; gap: boolean }[] = [];
    for (let i = 0; i <= now.index; i += every) {
      const p = track.points[i]!;
      const [px, py] = place(fit, p.x, p.y);
      let gap = false;
      for (let b = i - every + 1; b <= i; b++) gap ||= track.breaks.has(b);
      line.push({ x: px, y: py, kmh: p.kmh, gap });
    }
    line.push({ x, y, kmh: now.kmh, gap: false });
    const positions = this.ribbon.geometry.getAttribute("position") as THREE.BufferAttribute;
    const colours = this.ribbon.geometry.getAttribute("color") as THREE.BufferAttribute;
    line.forEach((p, k) => {
      const before = line[Math.max(0, k - 1)]!;
      const after = line[Math.min(line.length - 1, k + 1)]!;
      const length = Math.hypot(after.x - before.x, after.y - before.y) || 1;
      const nx = (-(after.y - before.y) / length) * (RIBBON_M / 2);
      const ny = ((after.x - before.x) / length) * (RIBBON_M / 2);
      positions.setXYZ(k * 2, p.x + nx, 0.1, -(p.y + ny));
      positions.setXYZ(k * 2 + 1, p.x - nx, 0.1, -(p.y - ny));
      const c = p.kmh > SPRINT_KMH ? this.sprint : p.kmh > HSR_KMH ? this.fast : this.colour;
      const recent = Math.max(0, 1 - (line.length - 1 - k) / 40);
      const alpha = p.gap || line[k + 1]?.gap ? 0 : 0.28 + 0.6 * recent;
      colours.setXYZW(k * 2, c.r, c.g, c.b, alpha);
      colours.setXYZW(k * 2 + 1, c.r, c.g, c.b, alpha);
    });
    positions.needsUpdate = true;
    colours.needsUpdate = true;
    this.ribbon.geometry.setDrawRange(0, (line.length - 1) * 6);
  }

  dispose() {
    this.things.forEach((t) => t.dispose());
  }
}

/** Far enough back that the whole pitch fits this picture, or the part of it that nothing floats over. */
const seat = (camera: THREE.Camera, left: number) => HOME.clone().multiplyScalar(stepBack(camera, HOME_ASPECT / (1 - 2 * left), MAX_BACK));

const ease = (k: number) => 1 - Math.pow(1 - k, 3);

/** Flies in, then stays free to turn. Following keeps the camera at a fixed distance, drifting slowly round the runner. */
function Rig({ model, reducedMotion, left }: { model: StageModel; reducedMotion: boolean; left: number }) {
  const controls = useRef<ComponentRef<typeof OrbitControls>>(null);
  const started = useRef<number | null>(null);
  const following = useRef({ goal: new THREE.Vector3(), offset: new THREE.Vector3(), last: null as number | null, seated: false });
  useFrame(({ camera }, delta) => {
    const c = controls.current;
    const follow = following.current;
    if (!c) return;
    started.current ??= performance.now();
    const k = reducedMotion ? 1 : Math.min(1, (performance.now() - started.current) / 1000 / FLY_S);
    if (k < 1 || !following.current.seated) {
      following.current.seated = k >= 1;
      camera.position.lerpVectors(FROM, seat(camera, left), ease(k));
      c.target.set(0, 0, 0);
      c.update();
      return;
    }
    const track = model.followId === null ? undefined : model.tracks.get(model.followId);
    const now = track?.at(model.timeOf(track));
    const step = reducedMotion ? 1 : Math.min(1, delta * 2.4);
    if (now) {
      const [x, y] = place(model.fit, now.x, now.y);
      follow.goal.set(x, 0, -y);
      follow.offset.copy(camera.position).sub(c.target);
      const length = follow.offset.length();
      follow.offset.multiplyScalar((length + (FOLLOW_M - length) * step) / length);
      if (!reducedMotion) follow.offset.applyAxisAngle(new THREE.Vector3(0, 1, 0), delta * 0.05);
      c.target.lerp(follow.goal, step);
      camera.position.copy(c.target).add(follow.offset);
      c.update();
    } else if (follow.last !== null) {
      // Let go: glide back to the stand once.
      const home = seat(camera, left);
      camera.position.lerp(home, step);
      c.target.lerp(new THREE.Vector3(0, 0, 0), step);
      c.update();
      if (camera.position.distanceTo(home) > 1) return;
    }
    follow.last = now ? model.followId : null;
  });
  return <OrbitControls ref={controls} makeDefault enableDamping maxPolarAngle={1.4} minDistance={10} maxDistance={240} />;
}
