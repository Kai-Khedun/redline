import { Line } from "@react-three/drei";
import { useFrame, useThree, type Dpr } from "@react-three/fiber";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import * as THREE from "three";
import { pitchMarkings } from "../pulse/geometry";

// The stadium every replay plays in: the pitch, the crowd, the floodlights, and the pieces that keep it fast. The Pulse,
// your own runs and live phones all use it. Metres map to three.js as (x, height, −y).

const STRIPE_M = 5.25;

/**
 * The WebGL renderer. In production, three.js's shader error check is off: it reads each shader's compile log right
 * after compiling, which makes the browser wait for every compile and freezes the page while the scene starts. In
 * development it stays on, so shader mistakes still show up.
 */
export function createRenderer(defaults: THREE.WebGLRendererParameters): THREE.WebGLRenderer {
  const renderer = new THREE.WebGLRenderer(defaults);
  renderer.debug.checkShaderErrors = import.meta.env.DEV;
  return renderer;
}

/**
 * A stadium drawn slower than this (seconds a frame) is drawn with fewer pixels instead. Going from extra sharp to
 * normal happens early, at under 45 a second; softer than normal only when it would stutter, at under 25.
 */
const SLOW_FRAME_S = [0.022, 0.04] as const;
const FRAMES_PER_CHECK = 12;
/** Sharpest first. Each step after the second draws about half as many pixels as the one before. */
const PIXEL_RATIOS: Dpr[] = [[1, 2], 1, 0.7, 0.5];

/** How sharp to draw the stadium. `lower` goes one step down, for computers with weak graphics. */
export function usePixelRatio() {
  const [step, setStep] = useState(0);
  const lower = useCallback(() => setStep((s) => Math.min(s + 1, PIXEL_RATIOS.length - 1)), []);
  return { dpr: PIXEL_RATIOS[step], slowFrameS: step === 0 ? SLOW_FRAME_S[0] : SLOW_FRAME_S[1], lower };
}

/** Calls `onSlow` whenever most of the last few frames were slow. One long pause, such as another tab, doesn't count. */
export function KeepSmooth({ slowFrameS, onSlow }: { slowFrameS: number; onSlow: () => void }) {
  const count = useRef({ frames: 0, slow: 0 });
  useFrame((_, deltaS) => {
    const c = count.current;
    c.frames += 1;
    if (deltaS > slowFrameS) c.slow += 1;
    if (c.frames < FRAMES_PER_CHECK) return;
    if (c.slow > FRAMES_PER_CHECK / 2) onSlow();
    count.current = { frames: 0, slow: 0 };
  });
  return null;
}

/**
 * Compiles every shader in the scene in parallel (three.js compileAsync, using KHR_parallel_shader_compile where the
 * browser has it) and only then starts the render loop. Without it the first frame waits for each compile in turn.
 */
export function WarmUp({ onReady }: { onReady: () => void }) {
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
export function Stadium() {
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
      <meshBasicMaterial map={texture} transparent opacity={0.1} depthWrite={false} side={THREE.DoubleSide} forceSinglePass blending={THREE.AdditiveBlending} fog={false} />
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

export function PitchModel({ lengthM, widthM }: { lengthM: number; widthM: number }) {
  // Every marking as separate short pieces (from, to, from, to…), so the whole pitch is one drawing.
  const lines = useMemo(
    () => pitchMarkings(lengthM, widthM).flatMap((line) => line.slice(1).flatMap(([x, y], i) => {
      const [fromX, fromY] = line[i]!;
      return [new THREE.Vector3(fromX, 0.03, -fromY), new THREE.Vector3(x, 0.03, -y)];
    })),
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
      <Line segments points={lines} color="#cfe8ff" lineWidth={4} transparent opacity={0.06} />
      <Line segments points={lines} color="#e8edf2" lineWidth={1.2} transparent opacity={0.55} />
    </group>
  );
}

/** A short label drawn on a canvas (no font download: the page's own faces). Wide enough for a first name. */
export function labelTexture(text: string): THREE.CanvasTexture {
  const canvas = document.createElement("canvas");
  canvas.width = text.length > 2 ? 256 : 64;
  canvas.height = 64;
  const ctx = canvas.getContext("2d");
  if (ctx) {
    ctx.font = text.length > 2 ? "500 34px 'Geist Sans', system-ui, sans-serif" : "700 34px 'Geist Mono', monospace";
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.lineWidth = 6;
    ctx.strokeStyle = "#07090b";
    ctx.strokeText(text, canvas.width / 2, 34);
    ctx.fillStyle = "#e8edf2";
    ctx.fillText(text, canvas.width / 2, 34);
  }
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  return texture;
}

/** A soft radial glow for the sprint flash. */
export function glowTexture(): THREE.CanvasTexture {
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

/** Moves the picture up or left by a share of its size, so the pitch stays clear of what floats over its edge. */
export function MovePicture({ up = 0, left = 0 }: { up?: number; left?: number }) {
  const camera = useThree((three) => three.camera);
  const { width, height } = useThree((three) => three.size);
  useEffect(() => {
    if (!(camera instanceof THREE.PerspectiveCamera) || (!up && !left)) return;
    camera.setViewOffset(width, height, left * width, up * height, width, height);
    return () => camera.clearViewOffset();
  }, [camera, up, left, width, height]);
  return null;
}

/** How much further back the camera sits when the picture is narrower than `aspect`, so the whole pitch still fits. */
export const stepBack = (camera: THREE.Camera, aspect: number, most: number) =>
  camera instanceof THREE.PerspectiveCamera ? Math.min(most, Math.max(1, aspect / camera.aspect)) : 1;
