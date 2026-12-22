import { Line, OrbitControls } from "@react-three/drei";
import { Canvas, useFrame, useThree } from "@react-three/fiber";
import { useEffect, useMemo, useRef, useState, type ComponentRef } from "react";
import * as THREE from "three";
import type { PulseManifest, PulsePlayer } from "../../api/types";
import { TEAM_COLOUR, ZONE_COLOUR, lightning, pitchMarkings, speedZone, sprintBolt } from "./geometry";
import { TRAIL_S } from "./Pitch2D";
import type { PulseController } from "./usePulseStream";

// Pitch metres (x along the length, y across) map to three.js as (x, height, −y).

// A seat high in the main stand: the whole 105 m length fits the wide stage at a 34° vertical field of view.
const HOME_CAMERA = new THREE.Vector3(0, 56, 96);
const FLY_FROM = new THREE.Vector3(-120, 96, 210);
const FLY_S = 3.2;
/** How far the camera sits from a followed player, and how long it takes to move in after a selection. */
const FOLLOW_DISTANCE_M = 58;
const FOLLOW_MOVE_S = 1.6;
const TRAIL_WIDTH_M = { low: 0.34, hsr: 0.75, sprint: 1.05 };
const STRIPE_M = 5.25;
const SCENERY_DELAY_MS = 120;
const FLASH_S = 0.45;
const MAX_TRAIL_POINTS = 64;
const BOLT_POINTS = 32;
const OFF_CAMERA_OPACITY = 0.35;

interface Props {
  manifest: PulseManifest;
  controller: PulseController;
  selectedId: number | null;
  follow: boolean;
  reducedMotion: boolean;
}

/** The 3D pitch (brief §4.3): a pitch floating in the dark, glowing lines, players as discs with numbers, the ball. */
export default function Pitch3D({ manifest, controller, selectedId, follow, reducedMotion }: Props) {
  // Nothing is drawn until the shaders are compiled (see WarmUp), so the first frame never freezes the page.
  const [frameloop, setFrameloop] = useState<"never" | "always">("never");
  // The stadium is scenery: it is built a moment after the pitch, so neither makes the page wait for both.
  const [scenery, setScenery] = useState(false);
  useEffect(() => {
    if (frameloop !== "always") return;
    const timer = setTimeout(() => setScenery(true), SCENERY_DELAY_MS);
    return () => clearTimeout(timer);
  }, [frameloop]);
  return (
    <div className="h-full w-full" role="img" aria-label={`3D replay of ${manifest.homeTeam} against ${manifest.awayTeam}. The meters table lists every player's values.`}>
      <Canvas frameloop={frameloop} camera={{ position: reducedMotion ? HOME_CAMERA : FLY_FROM, fov: 34, near: 0.5, far: 900 }} dpr={[1, 2]} gl={createRenderer}>
        <color attach="background" args={["#05070a"]} />
        <fog attach="fog" args={["#05070a", 170, 420]} />
        <ambientLight intensity={0.85} />
        <directionalLight position={[30, 90, 40]} intensity={1.1} />
        {scenery && <Stadium />}
        <PitchModel lengthM={manifest.pitchLengthM} widthM={manifest.pitchWidthM} />
        <Actors manifest={manifest} controller={controller} selectedId={selectedId} reducedMotion={reducedMotion} />
        <CameraRig controller={controller} followId={follow ? selectedId : null} reducedMotion={reducedMotion} />
        <WarmUp onReady={() => setFrameloop("always")} />
      </Canvas>
    </div>
  );
}

/**
 * The WebGL renderer. In production, three.js's shader error check is off: it reads each shader's compile log right
 * after compiling, which makes the browser wait for every compile and freezes the page while the scene starts. In
 * development it stays on, so shader mistakes still show up.
 */
function createRenderer(defaults: THREE.WebGLRendererParameters): THREE.WebGLRenderer {
  const renderer = new THREE.WebGLRenderer(defaults);
  renderer.debug.checkShaderErrors = import.meta.env.DEV;
  return renderer;
}

/**
 * Compiles every shader in the scene in parallel (three.js compileAsync, using KHR_parallel_shader_compile where the
 * browser has it) and only then starts the render loop. Without it the first frame waits for each compile in turn.
 */
function WarmUp({ onReady }: { onReady: () => void }) {
  const { gl, scene, camera } = useThree();
  useEffect(() => {
    let cancelled = false;
    gl.compileAsync(scene, camera)
      .catch(() => undefined) // a failed warm-up only means the first frame compiles as usual
      .finally(() => {
        if (!cancelled) onReady();
      });
    return () => {
      cancelled = true;
    };
    // Once, when the scene is first built.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  return null;
}

const TURF_MARGIN_M = 9;

/** Mown stripes, brightest where the floodlights cross and fading out past the touchlines, painted once on a canvas. */
function turfTexture(lengthM: number, widthM: number): THREE.CanvasTexture {
  const perM = 8;
  const canvas = document.createElement("canvas");
  canvas.width = (lengthM + TURF_MARGIN_M * 2) * perM;
  canvas.height = (widthM + TURF_MARGIN_M * 2) * perM;
  const ctx = canvas.getContext("2d");
  if (ctx) {
    const { width, height } = canvas;
    const margin = TURF_MARGIN_M * perM;
    ctx.fillStyle = "#0d221a";
    ctx.fillRect(0, 0, width, height);
    for (let i = 0; i < lengthM / STRIPE_M; i++) {
      ctx.fillStyle = i % 2 ? "#123326" : "#173f2f";
      ctx.fillRect(margin + i * STRIPE_M * perM, margin, STRIPE_M * perM + 1, height - margin * 2);
    }
    // Mowing across as well gives the faint checks of a real pitch.
    for (let j = 0; j < widthM / STRIPE_M; j += 2) {
      ctx.fillStyle = "rgba(255,255,255,0.022)";
      ctx.fillRect(margin, margin + j * STRIPE_M * perM, width - margin * 2, STRIPE_M * perM);
    }
    // Light: bright in the middle, dark at the corners.
    ctx.save();
    ctx.translate(width / 2, height / 2);
    ctx.scale(1, height / width);
    const light = ctx.createRadialGradient(0, 0, 0, 0, 0, width * 0.62);
    light.addColorStop(0, "rgba(190,240,215,0.16)");
    light.addColorStop(0.55, "rgba(0,0,0,0.05)");
    light.addColorStop(1, "rgba(3,6,8,0.86)");
    ctx.fillStyle = light;
    ctx.fillRect(-width, -width, width * 2, width * 2);
    ctx.restore();
    // Fade the outside edge to nothing.
    ctx.globalCompositeOperation = "destination-in";
    for (const [x1, y1] of [[width, 0], [0, height]] as const) {
      const fade = ctx.createLinearGradient(0, 0, x1, y1);
      const edge = margin / (x1 || y1);
      fade.addColorStop(0, "rgba(0,0,0,0)");
      fade.addColorStop(edge * 0.8, "#000");
      fade.addColorStop(1 - edge * 0.8, "#000");
      fade.addColorStop(1, "rgba(0,0,0,0)");
      ctx.fillStyle = fade;
      ctx.fillRect(0, 0, width, height);
    }
  }
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  texture.anisotropy = 8;
  return texture;
}

const SEAT_ROWS = 20;
const LAMPS = [[-70, -58], [70, -58], [-78, 58], [78, 58]] as const;

/**
 * The stadium at night: the crowd as points of light on an oval bowl (one draw call, fixed seats) and four floodlights
 * with soft beams. It is scenery, so it stays dim: the brightest things on screen are always the players' data.
 */
function Stadium() {
  const { gl, scene, camera } = useThree();
  const group = useRef<THREE.Group>(null);
  const [compiled, setCompiled] = useState(false);
  // Hidden until its shaders have compiled in the background (as in WarmUp), so switching it on never blocks a frame.
  useEffect(() => {
    let cancelled = false;
    if (!group.current) return;
    gl.compileAsync(group.current, camera, scene)
      .catch(() => undefined)
      .finally(() => {
        if (!cancelled) setCompiled(true);
      });
    return () => {
      cancelled = true;
    };
  }, [gl, scene, camera]);
  const { crowd, glow, beam } = useMemo(() => {
    const positions: number[] = [];
    const colours: number[] = [];
    for (let row = 0; row < SEAT_ROWS; row++) {
      const seats = 340 + row * 16;
      for (let i = 0; i < seats; i++) {
        const hash = Math.abs(Math.sin(i * 127.1 + row * 311.7) * 43758.5453) % 1;
        if (hash < 0.3) continue;
        const angle = (i / seats) * Math.PI * 2;
        positions.push(Math.cos(angle) * (76 + row * 2.6), 5 + row * 1.75, Math.sin(angle) * (56 + row * 2.6));
        const light = hash > 0.985 ? 1 : 0.1 + (hash - 0.3) * 0.34;
        colours.push(light * 0.8, light * 0.9, light);
      }
    }
    const geometry = new THREE.BufferGeometry();
    geometry.setAttribute("position", new THREE.Float32BufferAttribute(positions, 3));
    geometry.setAttribute("color", new THREE.Float32BufferAttribute(colours, 3));
    return { crowd: geometry, glow: glowTexture(), beam: beamTexture() };
  }, []);
  useEffect(() => () => { crowd.dispose(); glow.dispose(); beam.dispose(); }, [crowd, glow, beam]);
  return (
    <group ref={group} visible={compiled}>
      <points geometry={crowd}>
        <pointsMaterial vertexColors size={0.62} sizeAttenuation transparent opacity={0.9} depthWrite={false} blending={THREE.AdditiveBlending} />
      </points>
      {LAMPS.map(([x, z]) => (
        <group key={`${x},${z}`}>
          <sprite position={[x, 45, z]} scale={[20, 20, 1]}>
            <spriteMaterial map={glow} color="#dfeaff" transparent opacity={0.75} depthWrite={false} blending={THREE.AdditiveBlending} />
          </sprite>
          <Beam texture={beam} from={[x, 45, z]} to={[x * 0.25, 0, z * 0.2]} />
        </group>
      ))}
    </group>
  );
}

/** A soft cone of light from a lamp to the pitch. */
function Beam({ texture, from, to }: { texture: THREE.Texture; from: [number, number, number]; to: [number, number, number] }) {
  const { position, quaternion, length } = useMemo(() => {
    const a = new THREE.Vector3(...from);
    const b = new THREE.Vector3(...to);
    const axis = a.clone().sub(b);
    return {
      position: a.clone().add(b).multiplyScalar(0.5), length: axis.length(),
      quaternion: new THREE.Quaternion().setFromUnitVectors(new THREE.Vector3(0, 1, 0), axis.normalize()),
    };
  }, [from, to]);
  return (
    <mesh position={position} quaternion={quaternion}>
      <cylinderGeometry args={[0.6, 17, length, 28, 1, true]} />
      <meshBasicMaterial map={texture} transparent opacity={0.1} depthWrite={false} side={THREE.DoubleSide} blending={THREE.AdditiveBlending} fog={false} />
    </mesh>
  );
}

/** White at the lamp end, nothing at the pitch end. */
function beamTexture(): THREE.CanvasTexture {
  const canvas = document.createElement("canvas");
  canvas.width = 4;
  canvas.height = 128;
  const ctx = canvas.getContext("2d");
  if (ctx) {
    const fade = ctx.createLinearGradient(0, 0, 0, 128);
    fade.addColorStop(0, "rgba(220,235,255,1)");
    fade.addColorStop(0.5, "rgba(220,235,255,0.3)");
    fade.addColorStop(1, "rgba(220,235,255,0)");
    ctx.fillStyle = fade;
    ctx.fillRect(0, 0, 4, 128);
  }
  return new THREE.CanvasTexture(canvas);
}

function PitchModel({ lengthM, widthM }: { lengthM: number; widthM: number }) {
  const lines = useMemo(
    () => pitchMarkings(lengthM, widthM).map((line) => line.map(([x, y]) => new THREE.Vector3(x, 0.03, -y))),
    [lengthM, widthM],
  );
  const turf = useMemo(() => turfTexture(lengthM, widthM), [lengthM, widthM]);
  useEffect(() => () => turf.dispose(), [turf]);
  return (
    <group>
      <mesh rotation-x={-Math.PI / 2} position-y={-0.02}>
        <planeGeometry args={[lengthM + TURF_MARGIN_M * 2, widthM + TURF_MARGIN_M * 2]} />
        <meshBasicMaterial map={turf} transparent />
      </mesh>
      {lines.map((points, i) => (
        <group key={i}>
          <Line points={points} color="#cfe8ff" lineWidth={4} transparent opacity={0.06} />
          <Line points={points} color="#e8edf2" lineWidth={1.2} transparent opacity={0.55} />
        </group>
      ))}
    </group>
  );
}

interface Actor {
  id: number;
  root: THREE.Group;
  disc: THREE.MeshStandardMaterial;
  number: THREE.SpriteMaterial;
  ring: THREE.Mesh;
  halo: THREE.MeshBasicMaterial;
  trail: THREE.Mesh;
  bolt: THREE.Line;
  flash: THREE.Sprite;
  wasSprinting: boolean;
  flashStartMs: number;
  dispose: () => void;
}

function Actors({ manifest, controller, selectedId, reducedMotion }: Omit<Props, "follow">) {
  const rig = useMemo(() => new ActorRig(manifest), [manifest]);
  useEffect(() => () => rig.dispose(), [rig]);
  useFrame(() => rig.update(controller, selectedId, reducedMotion));
  return (
    <group>
      {rig.actors.map((a) => (
        <group key={a.id}>
          <primitive object={a.root} />
          <primitive object={a.trail} />
          <primitive object={a.bolt} />
          <primitive object={a.flash} />
        </group>
      ))}
      <primitive object={rig.ball} />
    </group>
  );
}

/**
 * The players, their trails and the ball as three.js objects, moved every animation frame without React re-rendering.
 * Kept in a class so all per-frame mutation happens in one place.
 */
class ActorRig {
  readonly actors: Actor[];
  readonly ball = new THREE.Mesh(new THREE.SphereGeometry(0.35, 16, 12), new THREE.MeshBasicMaterial({ color: "#ffffff" }));
  private readonly glow = glowTexture();
  private readonly colour = new THREE.Color();
  private readonly zoneColour = { hsr: new THREE.Color(ZONE_COLOUR.hsr), sprint: new THREE.Color(ZONE_COLOUR.sprint) };
  private readonly trailFrames: number;

  constructor(private readonly manifest: PulseManifest) {
    this.actors = manifest.players.map((p) => createActor(p, this.glow));
    this.trailFrames = TRAIL_S * manifest.frameRateHz;
  }

  update(controller: PulseController, selectedId: number | null, reducedMotion: boolean) {
    const now = performance.now();
    const index = controller.frameIndex(now);
    const frame = controller.buffer.sample(index);
    const thresholds = this.manifest.thresholds;
    const seed = reducedMotion ? 1 : Math.floor(now / 70);
    for (const a of this.actors) {
      const p = frame?.players.get(a.id);
      a.root.visible = !!p;
      a.trail.visible = !!p;
      if (!p) {
        a.bolt.visible = false;
        a.flash.visible = false;
        continue;
      }
      a.root.position.set(p.x, 0, -p.y);
      const opacity = p.detected ? 1 : OFF_CAMERA_OPACITY;
      a.disc.opacity = opacity;
      a.number.opacity = opacity;
      a.halo.opacity = 0.42 * opacity;
      a.ring.visible = a.id === selectedId;

      // Speed-coloured trail: a flat ribbon that widens with the speed zone and fades towards the tail.
      const trail = controller.buffer.trail(a.id, index, this.trailFrames).slice(-MAX_TRAIL_POINTS);
      const positions = a.trail.geometry.getAttribute("position") as THREE.BufferAttribute;
      const colours = a.trail.geometry.getAttribute("color") as THREE.BufferAttribute;
      trail.forEach((q, k) => {
        const zone = speedZone(q.speed, thresholds);
        const before = trail[Math.max(0, k - 1)]!;
        const after = trail[Math.min(trail.length - 1, k + 1)]!;
        const length = Math.hypot(after.x - before.x, after.y - before.y) || 1;
        const half = (TRAIL_WIDTH_M[zone] * (0.25 + 0.75 * (k / trail.length))) / 2;
        const nx = (-(after.y - before.y) / length) * half;
        const ny = ((after.x - before.x) / length) * half;
        positions.setXYZ(k * 2, q.x + nx, 0.12, -(q.y + ny));
        positions.setXYZ(k * 2 + 1, q.x - nx, 0.12, -(q.y - ny));
        this.colour.copy(zone === "low" ? a.disc.color : this.zoneColour[zone]);
        const alpha = Math.pow(k / trail.length, 1.6) * (p.detected ? 0.95 : 0.3);
        colours.setXYZW(k * 2, this.colour.r, this.colour.g, this.colour.b, alpha);
        colours.setXYZW(k * 2 + 1, this.colour.r, this.colour.g, this.colour.b, alpha);
      });
      positions.needsUpdate = true;
      colours.needsUpdate = true;
      a.trail.geometry.setDrawRange(0, Math.max(0, trail.length - 1) * 6);

      // Sprint lightning: once a camera-seen sprint has lasted the sprint dwell (the same rule as the sprint meter), an
      // electric bolt along that stretch of trail and a short flash.
      const sprint = sprintBolt(trail, this.manifest.frameRateHz, thresholds);
      if (sprint) {
        const bolt = lightning(sprint.slice(-BOLT_POINTS), 0.8, seed + a.id);
        const boltPositions = a.bolt.geometry.getAttribute("position") as THREE.BufferAttribute;
        bolt.forEach((b, k) => boltPositions.setXYZ(k, b.x, 0.5, -b.y));
        boltPositions.needsUpdate = true;
        a.bolt.geometry.setDrawRange(0, bolt.length);
        a.bolt.visible = true;
      } else {
        a.bolt.visible = false;
      }
      if (sprint && !a.wasSprinting && !reducedMotion) {
        a.flashStartMs = now;
      }
      a.wasSprinting = !!sprint;
      const age = (now - a.flashStartMs) / 1000;
      a.flash.visible = age >= 0 && age < FLASH_S;
      if (a.flash.visible) {
        a.flash.position.set(p.x, 1, -p.y);
        a.flash.scale.setScalar(3 + 9 * (age / FLASH_S));
        (a.flash.material as THREE.SpriteMaterial).opacity = 1 - age / FLASH_S;
      }
    }
    this.ball.visible = !!frame?.ball;
    if (frame?.ball) {
      this.ball.position.set(frame.ball.x, 0.35 + frame.ball.z, -frame.ball.y);
    }
  }

  dispose() {
    this.actors.forEach((a) => a.dispose());
    this.glow.dispose();
    this.ball.geometry.dispose();
    (this.ball.material as THREE.Material).dispose();
  }
}

function createActor(player: PulsePlayer, glow: THREE.Texture): Actor {
  const colour = TEAM_COLOUR[player.team === "Away" ? "Away" : "Home"];
  const disc = new THREE.MeshStandardMaterial({ color: colour, emissive: colour, emissiveIntensity: 0.55, transparent: true });
  const discMesh = new THREE.Mesh(new THREE.CylinderGeometry(0.85, 1.05, 0.8, 32), disc);
  discMesh.position.y = 0.4;

  // The player's light on the grass.
  const halo = new THREE.MeshBasicMaterial({ map: glow, color: colour, transparent: true, opacity: 0.42, depthWrite: false, blending: THREE.AdditiveBlending });
  const haloMesh = new THREE.Mesh(new THREE.PlaneGeometry(7.5, 7.5), halo);
  haloMesh.rotation.x = -Math.PI / 2;
  haloMesh.position.y = 0.03;

  const numberTexture = shirtTexture(player.shirtNumber);
  const number = new THREE.SpriteMaterial({ map: numberTexture, transparent: true, depthWrite: false });
  const numberSprite = new THREE.Sprite(number);
  numberSprite.position.y = 3;
  numberSprite.scale.set(3, 3, 1);

  const ring = new THREE.Mesh(new THREE.RingGeometry(1.45, 1.8, 40), new THREE.MeshBasicMaterial({ color: "#d4ff3a", side: THREE.DoubleSide }));
  ring.rotation.x = -Math.PI / 2;
  ring.position.y = 0.05;
  ring.visible = false;

  const root = new THREE.Group();
  root.add(haloMesh, discMesh, numberSprite, ring);

  const trailGeometry = new THREE.BufferGeometry();
  // A ribbon: two edge points per trail position, two triangles between neighbours.
  trailGeometry.setAttribute("position", new THREE.BufferAttribute(new Float32Array(MAX_TRAIL_POINTS * 2 * 3), 3));
  trailGeometry.setAttribute("color", new THREE.BufferAttribute(new Float32Array(MAX_TRAIL_POINTS * 2 * 4), 4));
  trailGeometry.setIndex(Array.from({ length: MAX_TRAIL_POINTS - 1 }, (_, k) => [k * 2, k * 2 + 1, k * 2 + 2, k * 2 + 1, k * 2 + 3, k * 2 + 2]).flat());
  const trail = new THREE.Mesh(trailGeometry, new THREE.MeshBasicMaterial({ vertexColors: true, transparent: true, depthWrite: false, side: THREE.DoubleSide, blending: THREE.AdditiveBlending }));
  trail.frustumCulled = false;

  const boltGeometry = new THREE.BufferGeometry();
  boltGeometry.setAttribute("position", new THREE.BufferAttribute(new Float32Array(BOLT_POINTS * 3), 3));
  const bolt = new THREE.Line(boltGeometry, new THREE.LineBasicMaterial({ color: "#f4ffd0", transparent: true, opacity: 0.95 }));
  bolt.frustumCulled = false;
  bolt.visible = false;

  const flash = new THREE.Sprite(new THREE.SpriteMaterial({ map: glow, color: "#d4ff3a", transparent: true, depthWrite: false, blending: THREE.AdditiveBlending }));
  flash.visible = false;

  return {
    id: player.objectId, root, disc, number, ring, halo, trail, bolt, flash, wasSprinting: false, flashStartMs: -Infinity,
    dispose: () => {
      discMesh.geometry.dispose();
      disc.dispose();
      numberTexture.dispose();
      number.dispose();
      haloMesh.geometry.dispose();
      halo.dispose();
      ring.geometry.dispose();
      (ring.material as THREE.Material).dispose();
      trailGeometry.dispose();
      (trail.material as THREE.Material).dispose();
      boltGeometry.dispose();
      (bolt.material as THREE.Material).dispose();
      (flash.material as THREE.Material).dispose();
    },
  };
}

/** Shirt number drawn on a canvas (no font download: the page's own Geist Mono, or monospace). */
function shirtTexture(shirt: number): THREE.CanvasTexture {
  const canvas = document.createElement("canvas");
  canvas.width = 64;
  canvas.height = 64;
  const ctx = canvas.getContext("2d");
  if (ctx) {
    ctx.font = "700 34px 'Geist Mono', monospace";
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.lineWidth = 6;
    ctx.strokeStyle = "#07090b";
    ctx.strokeText(String(shirt), 32, 34);
    ctx.fillStyle = "#e8edf2";
    ctx.fillText(String(shirt), 32, 34);
  }
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  return texture;
}

/** A soft radial glow for the sprint flash. */
function glowTexture(): THREE.CanvasTexture {
  const canvas = document.createElement("canvas");
  canvas.width = 64;
  canvas.height = 64;
  const ctx = canvas.getContext("2d");
  if (ctx) {
    const gradient = ctx.createRadialGradient(32, 32, 0, 32, 32, 32);
    gradient.addColorStop(0, "rgba(255,255,255,1)");
    gradient.addColorStop(0.35, "rgba(255,255,255,0.45)");
    gradient.addColorStop(1, "rgba(255,255,255,0)");
    ctx.fillStyle = gradient;
    ctx.fillRect(0, 0, 64, 64);
  }
  return new THREE.CanvasTexture(canvas);
}

const easeInOutCubic = (k: number) => (k < 0.5 ? 4 * k * k * k : 1 - Math.pow(-2 * k + 2, 3) / 2);

/** Camera fly-in (skipped with reduced motion), then orbit controls; follow-cam glides the target to the selected player. */
function CameraRig({ controller, followId, reducedMotion }: { controller: PulseController; followId: number | null; reducedMotion: boolean }) {
  const controls = useRef<ComponentRef<typeof OrbitControls>>(null);
  const fly = useRef<{ startMs: number | null; done: boolean }>({ startMs: null, done: reducedMotion });
  const goal = useMemo(() => new THREE.Vector3(), []);
  const moveIn = useRef<{ id: number | null; untilMs: number }>({ id: null, untilMs: 0 });

  useFrame(({ camera }, delta) => {
    const c = controls.current;
    if (!c) return;
    const now = performance.now();
    if (!fly.current.done) {
      fly.current.startMs ??= now;
      const k = easeInOutCubic(Math.min(1, (now - fly.current.startMs) / 1000 / FLY_S));
      camera.position.lerpVectors(FLY_FROM, HOME_CAMERA, k);
      c.target.set(0, 0, 0);
      c.enabled = false;
      c.update();
      if (k >= 1) {
        fly.current.done = true;
        c.enabled = true;
      }
      return;
    }
    if (moveIn.current.id !== followId) {
      moveIn.current = { id: followId, untilMs: now + FOLLOW_MOVE_S * 1000 };
    }
    if (followId === null) return;
    const p = controller.buffer.sample(controller.frameIndex(now))?.players.get(followId);
    if (!p) return;
    goal.set(p.x, 0, -p.y).sub(c.target).multiplyScalar(Math.min(1, delta * 3));
    c.target.add(goal);
    camera.position.add(goal);
    // Move in once after a selection; from then on the viewer's own zoom is left alone.
    if (now < moveIn.current.untilMs) {
      const offset = camera.position.clone().sub(c.target);
      const length = offset.length();
      const wanted = reducedMotion ? FOLLOW_DISTANCE_M : length + (FOLLOW_DISTANCE_M - length) * Math.min(1, delta * 2.6);
      camera.position.copy(c.target).add(offset.multiplyScalar(wanted / length));
    }
    c.update();
  });

  return <OrbitControls ref={controls} makeDefault enableDamping maxPolarAngle={1.38} minDistance={10} maxDistance={260} />;
}
