import { Line, OrbitControls } from "@react-three/drei";
import { Canvas, useFrame, useThree } from "@react-three/fiber";
import { useEffect, useMemo, useRef, useState, type ComponentRef } from "react";
import * as THREE from "three";
import type { PulseManifest, PulsePlayer } from "../../api/types";
import { TEAM_COLOUR, ZONE_COLOUR, lightning, pitchMarkings, speedZone, sprintBolt } from "./geometry";
import { TRAIL_S } from "./Pitch2D";
import type { PulseController } from "./usePulseStream";

// Pitch metres (x along the length, y across) map to three.js as (x, height, −y).

// Far enough back that the whole 105 m length fits a 16:10 view at a 38° vertical field of view.
const HOME_CAMERA = new THREE.Vector3(0, 74, 86);
const FLY_FROM = new THREE.Vector3(-55, 175, 205);
const FLY_S = 2.6;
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
  return (
    <div className="h-full w-full" role="img" aria-label={`3D replay of ${manifest.homeTeam} against ${manifest.awayTeam}. The meters table lists every player's values.`}>
      <Canvas frameloop={frameloop} camera={{ position: reducedMotion ? HOME_CAMERA : FLY_FROM, fov: 38, near: 0.5, far: 900 }} dpr={[1, 2]} gl={createRenderer}>
        <color attach="background" args={["#07090b"]} />
        <fog attach="fog" args={["#07090b", 140, 320]} />
        <ambientLight intensity={0.7} />
        <directionalLight position={[30, 90, 40]} intensity={0.9} />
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

function PitchModel({ lengthM, widthM }: { lengthM: number; widthM: number }) {
  const lines = useMemo(
    () => pitchMarkings(lengthM, widthM).map((line) => line.map(([x, y]) => new THREE.Vector3(x, 0.03, -y))),
    [lengthM, widthM],
  );
  return (
    <group>
      <mesh rotation-x={-Math.PI / 2} position-y={-0.02}>
        <planeGeometry args={[lengthM + 8, widthM + 8]} />
        <meshStandardMaterial color="#0b1310" roughness={0.95} />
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
  trail: THREE.Line;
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
      a.ring.visible = a.id === selectedId;

      // Speed-coloured trail, fading towards the tail.
      const trail = controller.buffer.trail(a.id, index, this.trailFrames).slice(-MAX_TRAIL_POINTS);
      const positions = a.trail.geometry.getAttribute("position") as THREE.BufferAttribute;
      const colours = a.trail.geometry.getAttribute("color") as THREE.BufferAttribute;
      trail.forEach((q, k) => {
        positions.setXYZ(k, q.x, 0.12, -q.y);
        const zone = speedZone(q.speed, thresholds);
        this.colour.copy(zone === "low" ? a.disc.color : this.zoneColour[zone]);
        colours.setXYZW(k, this.colour.r, this.colour.g, this.colour.b, (k / trail.length) * (p.detected ? 0.9 : 0.3));
      });
      positions.needsUpdate = true;
      colours.needsUpdate = true;
      a.trail.geometry.setDrawRange(0, trail.length);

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
  const disc = new THREE.MeshStandardMaterial({ color: colour, emissive: colour, emissiveIntensity: 0.45, transparent: true });
  const discMesh = new THREE.Mesh(new THREE.CylinderGeometry(0.95, 0.95, 0.35, 28), disc);
  discMesh.position.y = 0.18;

  const numberTexture = shirtTexture(player.shirtNumber);
  const number = new THREE.SpriteMaterial({ map: numberTexture, transparent: true, depthWrite: false });
  const numberSprite = new THREE.Sprite(number);
  numberSprite.position.y = 2.4;
  numberSprite.scale.set(2.4, 2.4, 1);

  const ring = new THREE.Mesh(new THREE.RingGeometry(1.45, 1.8, 40), new THREE.MeshBasicMaterial({ color: "#d4ff3a", side: THREE.DoubleSide }));
  ring.rotation.x = -Math.PI / 2;
  ring.position.y = 0.05;
  ring.visible = false;

  const root = new THREE.Group();
  root.add(discMesh, numberSprite, ring);

  const trailGeometry = new THREE.BufferGeometry();
  trailGeometry.setAttribute("position", new THREE.BufferAttribute(new Float32Array(MAX_TRAIL_POINTS * 3), 3));
  trailGeometry.setAttribute("color", new THREE.BufferAttribute(new Float32Array(MAX_TRAIL_POINTS * 4), 4));
  const trail = new THREE.Line(trailGeometry, new THREE.LineBasicMaterial({ vertexColors: true, transparent: true, depthWrite: false }));
  trail.frustumCulled = false;

  const boltGeometry = new THREE.BufferGeometry();
  boltGeometry.setAttribute("position", new THREE.BufferAttribute(new Float32Array(BOLT_POINTS * 3), 3));
  const bolt = new THREE.Line(boltGeometry, new THREE.LineBasicMaterial({ color: "#f4ffd0", transparent: true, opacity: 0.95 }));
  bolt.frustumCulled = false;
  bolt.visible = false;

  const flash = new THREE.Sprite(new THREE.SpriteMaterial({ map: glow, color: "#d4ff3a", transparent: true, depthWrite: false, blending: THREE.AdditiveBlending }));
  flash.visible = false;

  return {
    id: player.objectId, root, disc, number, ring, trail, bolt, flash, wasSprinting: false, flashStartMs: -Infinity,
    dispose: () => {
      discMesh.geometry.dispose();
      disc.dispose();
      numberTexture.dispose();
      number.dispose();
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
    if (followId === null) return;
    const p = controller.buffer.sample(controller.frameIndex(now))?.players.get(followId);
    if (!p) return;
    goal.set(p.x, 0, -p.y).sub(c.target).multiplyScalar(Math.min(1, delta * 3));
    c.target.add(goal);
    camera.position.add(goal);
    c.update();
  });

  return <OrbitControls ref={controls} makeDefault enableDamping maxPolarAngle={1.38} minDistance={10} maxDistance={260} />;
}
