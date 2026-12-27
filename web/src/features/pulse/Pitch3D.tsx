import { OrbitControls } from "@react-three/drei";
import { Canvas, useFrame } from "@react-three/fiber";
import { useEffect, useMemo, useRef, useState, type ComponentRef } from "react";
import * as THREE from "three";
import type { PulseManifest } from "../../api/types";
import { KeepSmooth, MovePicture, PitchModel, Stadium, WarmUp, createRenderer, stepBack, usePixelRatio } from "../stadium/StadiumScene";
import { MomentLight } from "./momentLight";
import { PlayerField } from "./playerField";
import type { PulseController } from "./usePulseStream";

// Pitch metres (x along the length, y across) map to three.js as (x, height, −y).

// A seat high in the main stand: the whole 105 m length fits a picture this wide at a 34° vertical field of view.
// A narrower one gets a seat further back.
const HOME_CAMERA = new THREE.Vector3(0, 56, 96);
const HOME_ASPECT = 2.25;
const MAX_BACK = 1.55;
const FLY_FROM = new THREE.Vector3(-120, 96, 210);
const FLY_S = 3.2;
/** How far the camera sits from a followed player, and how long it takes to move in after a selection. */
const FOLLOW_DISTANCE_M = 58;
/** In a big moment the camera comes this close. */
const CLOSE_DISTANCE_M = 34;
const FOLLOW_MOVE_S = 1.6;
/** Following a player on the near touchline, the camera aims this far inside it, so the pitch fills the picture and not the dark in front of it. */
const AIM_INSIDE_M = 10;
const SCENERY_DELAY_MS = 120;

interface Props {
  manifest: PulseManifest;
  controller: PulseController;
  selectedId: number | null;
  follow: boolean;
  /** A big moment is playing: move in. */
  close: boolean;
  reducedMotion: boolean;
  /** Room for the controls that float over the picture: moves the pitch up by this share of the height. */
  up: number;
}

/** The 3D pitch (brief §4.3): a pitch floating in the dark, glowing lines, players as discs with numbers, the ball. */
export default function Pitch3D({ manifest, controller, selectedId, follow, close, reducedMotion, up }: Props) {
  // Nothing is drawn until the shaders are compiled (see WarmUp), so the first frame never freezes the page.
  const [frameloop, setFrameloop] = useState<"never" | "always">("never");
  // The stadium is scenery: it is built a moment after the pitch, so neither makes the page wait for both.
  const [scenery, setScenery] = useState(false);
  const { dpr, slowFrameS, lower } = usePixelRatio();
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
        {scenery && <Stadium />}
        <PitchModel lengthM={manifest.pitchLengthM} widthM={manifest.pitchWidthM} />
        <Players manifest={manifest} controller={controller} selectedId={selectedId} close={close} reducedMotion={reducedMotion} />
        <MovePicture up={up} />
        <CameraRig controller={controller} followId={follow ? selectedId : null} distanceM={close ? CLOSE_DISTANCE_M : FOLLOW_DISTANCE_M} nearestZ={manifest.pitchWidthM / 2 - AIM_INSIDE_M} reducedMotion={reducedMotion} />
        <KeepSmooth slowFrameS={slowFrameS} onSlow={lower} />
        <WarmUp onReady={() => setFrameloop("always")} />
      </Canvas>
    </div>
  );
}

/** Everything that moves, updated on every frame without React re-rendering (see playerField.ts). */
function Players({ manifest, controller, selectedId, close, reducedMotion }: Omit<Props, "follow" | "up">) {
  const field = useMemo(() => new PlayerField(manifest), [manifest]);
  const light = useMemo(() => new MomentLight(manifest.moments, manifest.frameRateHz), [manifest]);
  useEffect(() => () => { field.dispose(); light.dispose(); }, [field, light]);
  useFrame(() => {
    field.update(controller, selectedId, reducedMotion, close);
    light.update(controller.frameIndex(performance.now()), reducedMotion);
  });
  return <><primitive object={field.group} /><primitive object={light.group} /></>;
}

const easeInOutCubic = (k: number) => (k < 0.5 ? 4 * k * k * k : 1 - Math.pow(-2 * k + 2, 3) / 2);

/** Camera fly-in (skipped with reduced motion), then orbit controls; follow-cam glides the target to the selected player. */
function CameraRig({ controller, followId, distanceM, nearestZ, reducedMotion }: { controller: PulseController; followId: number | null; distanceM: number; nearestZ: number; reducedMotion: boolean }) {
  const controls = useRef<ComponentRef<typeof OrbitControls>>(null);
  const fly = useRef<{ startMs: number | null; done: boolean }>({ startMs: null, done: false });
  const goal = useMemo(() => new THREE.Vector3(), []);
  const moveIn = useRef<{ id: number | null; distanceM: number; untilMs: number }>({ id: null, distanceM, untilMs: 0 });

  useFrame(({ camera }, delta) => {
    const c = controls.current;
    if (!c) return;
    const now = performance.now();
    if (!fly.current.done) {
      const home = HOME_CAMERA.clone().multiplyScalar(stepBack(camera, HOME_ASPECT, MAX_BACK));
      fly.current.startMs ??= now;
      const k = easeInOutCubic(reducedMotion ? 1 : Math.min(1, (now - fly.current.startMs) / 1000 / FLY_S));
      camera.position.lerpVectors(FLY_FROM, home, k);
      c.target.set(0, 0, 0);
      c.enabled = false;
      c.update();
      if (k >= 1) {
        fly.current.done = true;
        c.enabled = true;
      }
      return;
    }
    if (moveIn.current.id !== followId || moveIn.current.distanceM !== distanceM) {
      moveIn.current = { id: followId, distanceM, untilMs: now + FOLLOW_MOVE_S * 1000 };
    }
    if (followId === null) return;
    const p = controller.buffer.sample(controller.frameIndex(now))?.players.get(followId);
    if (!p) return;
    goal.set(p.x, 0, Math.min(nearestZ, -p.y)).sub(c.target).multiplyScalar(Math.min(1, delta * 3));
    c.target.add(goal);
    camera.position.add(goal);
    // Move in once after a selection; from then on the viewer's own zoom is left alone.
    if (now < moveIn.current.untilMs) {
      const offset = camera.position.clone().sub(c.target);
      const length = offset.length();
      const wanted = reducedMotion ? distanceM : length + (distanceM - length) * Math.min(1, delta * 2.6);
      camera.position.copy(c.target).add(offset.multiplyScalar(wanted / length));
    }
    c.update();
  });

  return <OrbitControls ref={controls} makeDefault enableDamping maxPolarAngle={1.38} minDistance={10} maxDistance={260} />;
}
