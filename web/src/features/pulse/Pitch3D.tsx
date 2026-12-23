import { OrbitControls } from "@react-three/drei";
import { Canvas, useFrame } from "@react-three/fiber";
import { useEffect, useMemo, useRef, useState, type ComponentRef } from "react";
import * as THREE from "three";
import type { PulseManifest, PulsePlayer } from "../../api/types";
import { KeepSmooth, PitchModel, Stadium, WarmUp, createRenderer, glowTexture, labelTexture, usePixelRatio } from "../stadium/StadiumScene";
import { TEAM_COLOUR, ZONE_COLOUR, lightning, speedZone, sprintBolt } from "./geometry";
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
  const { dpr, lower } = usePixelRatio();
  useEffect(() => {
    if (frameloop !== "always") return;
    const timer = setTimeout(() => setScenery(true), SCENERY_DELAY_MS);
    return () => clearTimeout(timer);
  }, [frameloop]);
  return (
    <div className="h-full w-full" role="img" aria-label={`3D replay of ${manifest.homeTeam} against ${manifest.awayTeam}. The meters table lists every player's values.`}>
      <Canvas frameloop={frameloop} camera={{ position: reducedMotion ? HOME_CAMERA : FLY_FROM, fov: 34, near: 0.5, far: 900 }} dpr={dpr} gl={createRenderer}>
        <color attach="background" args={["#05070a"]} />
        <fog attach="fog" args={["#05070a", 170, 420]} />
        <ambientLight intensity={0.85} />
        <directionalLight position={[30, 90, 40]} intensity={1.1} />
        {scenery && <Stadium />}
        <PitchModel lengthM={manifest.pitchLengthM} widthM={manifest.pitchWidthM} />
        <Actors manifest={manifest} controller={controller} selectedId={selectedId} reducedMotion={reducedMotion} />
        <CameraRig controller={controller} followId={follow ? selectedId : null} reducedMotion={reducedMotion} />
        <KeepSmooth onSlow={lower} />
        <WarmUp onReady={() => setFrameloop("always")} />
      </Canvas>
    </div>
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

  const numberTexture = labelTexture(String(player.shirtNumber));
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
