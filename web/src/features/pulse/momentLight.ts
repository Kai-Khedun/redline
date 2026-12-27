import * as THREE from "three";
import type { PulseMoment } from "../../api/types";
import { KINDS, type MomentKind } from "./reel";

// The light where a big moment happens: a ring that races out over the grass and a beam that shows where to look. Its age is
// match time, so in slow motion the light slows down too.

const LIFE_S = 1.6;
const RING_SIZE_M = 20;
const BEAM_HEIGHT_M = 16;
const BEAM_RADIUS_M = 0.8;
const FINISH = "\n#include <tonemapping_fragment>\n#include <colorspace_fragment>\n";

export class MomentLight {
  readonly group = new THREE.Group();
  private readonly uniforms = { age: { value: 0 }, tint: { value: new THREE.Color() }, cracks: { value: 0 }, still: { value: 0 } };
  private readonly colours = Object.fromEntries(Object.entries(KINDS).map(([k, v]) => [k, new THREE.Color(v.colour)])) as Record<MomentKind, THREE.Color>;

  constructor(private readonly moments: PulseMoment[], private readonly frameRateHz: number) {
    const shared = { uniforms: this.uniforms, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, side: THREE.DoubleSide };
    const vertexShader = "varying vec2 vUv; void main() { vUv = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }";
    const ring = new THREE.Mesh(new THREE.PlaneGeometry(RING_SIZE_M, RING_SIZE_M).rotateX(-Math.PI / 2).translate(0, 0.08, 0), new THREE.ShaderMaterial({
      ...shared, vertexShader,
      // Two rings that start fast and slow down; a hard stop also cracks the ground (thin rays from the middle).
      fragmentShader: `uniform float age; uniform vec3 tint; uniform float cracks; uniform float still; varying vec2 vUv;
        void main() {
          vec2 p = (vUv - 0.5) * 2.0; float d = length(p); float angle = atan(p.y, p.x);
          float front = mix(1.0 - pow(1.0 - age, 3.0), 0.45, still);
          float rings = smoothstep(0.07, 0.0, abs(d - front * 0.93)) + 0.5 * smoothstep(0.045, 0.0, abs(d - front * 0.6));
          float rays = cracks * pow(abs(sin(angle * 5.0 + 1.7 * sin(angle * 2.0))), 40.0) * smoothstep(front, front * 0.15, d);
          float light = rings + rays + 0.9 * exp(-d * d * 26.0);
          gl_FragColor = vec4(tint * 1.7, min(1.0, light) * pow(1.0 - age, 1.1)); ${FINISH}
        }`,
    }));
    const beam = new THREE.Mesh(new THREE.CylinderGeometry(BEAM_RADIUS_M, BEAM_RADIUS_M, BEAM_HEIGHT_M, 24, 1, true).translate(0, BEAM_HEIGHT_M / 2, 0), new THREE.ShaderMaterial({
      ...shared, vertexShader,
      fragmentShader: `uniform float age; uniform vec3 tint; varying vec2 vUv; void main() { gl_FragColor = vec4(tint * 1.5, 0.6 * pow(1.0 - vUv.y, 2.2) * pow(1.0 - age, 1.6)); ${FINISH} }`,
    }));
    this.group.add(ring, beam);
    this.group.visible = false;
  }

  update(index: number, reducedMotion: boolean) {
    const moment = momentAt(this.moments, index, this.frameRateHz);
    this.group.visible = moment !== null;
    if (!moment) return;
    this.uniforms.age.value = (index - moment.peakIndex) / this.frameRateHz / LIFE_S;
    this.uniforms.tint.value = this.colours[moment.kind as MomentKind];
    this.uniforms.cracks.value = moment.kind === "Stop" ? 1 : 0;
    this.uniforms.still.value = reducedMotion ? 1 : 0;
    this.group.position.set(moment.x, 0, -moment.y);
  }

  dispose() {
    for (const thing of this.group.children as THREE.Mesh<THREE.BufferGeometry, THREE.Material>[]) {
      thing.geometry.dispose();
      thing.material.dispose();
    }
  }
}

/** The moment whose light is on at this frame: the latest one that hit less than LIFE_S ago. */
export function momentAt(moments: PulseMoment[], index: number, frameRateHz: number): PulseMoment | null {
  let latest: PulseMoment | null = null;
  for (const m of moments) {
    const ageS = (index - m.peakIndex) / frameRateHz;
    if (ageS >= 0 && ageS < LIFE_S && m.peakIndex >= (latest?.peakIndex ?? 0)) latest = m;
  }
  return latest;
}

/** How far through its life a moment's light is (0–1). */
export const lightAge = (m: PulseMoment, index: number, frameRateHz: number) => (index - m.peakIndex) / frameRateHz / LIFE_S;
