import { fit } from "../../ui/line/light";
import type { View } from "./filmScene";

// The still part of the landing film, drawn by the graphics chip: the grass with its lines, and the crowd. The seats and
// the pitch never change, so they are sent once; after that each frame only sends where the camera is. The dots, trails
// and charts are drawn on a second canvas on top (filmScene.ts). A browser without WebGL shows those on plain dark.

const SEAT_ROWS = 15;
/** The grass goes on this far past the lines, fading into the dark. */
const APRON_M = 13;
/** Numbers per seat: x, y, height, brightness, twinkle (0 for a steady light, otherwise its place in the rhythm). */
const SEAT_NUMBERS = 5;

const GROUND_VERTEX = `#version 300 es
  uniform mat4 camera; uniform vec2 halfPitch; layout(location = 0) in vec2 corner; out vec2 at;
  void main() { at = corner * (halfPitch + ${APRON_M.toFixed(1)}); gl_Position = camera * vec4(at, 0.0, 1.0); }`;

/** Works out, for the piece of grass under each pixel, which stripe it is in and whether a line runs through it. */
const GROUND_PIXEL = `#version 300 es
  precision highp float;
  uniform vec2 halfPitch; uniform float fade; uniform float linePx; in vec2 at; out vec4 colour;

  // 1 on the line where the distance d (in metres) is zero, softened over one pixel so it stays smooth from far away.
  float line(float d) { return 1.0 - smoothstep(linePx * 0.5 - 0.5, linePx * 0.5 + 0.5, abs(d) / max(fwidth(d), 1e-5)); }
  float box(vec2 p, vec2 centre, vec2 halfSize) { vec2 q = abs(p - centre) - halfSize; return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0); }

  void main() {
    float L = halfPitch.x, W = halfPitch.y;
    vec2 p = abs(at);                       // both halves are the same, so only one is described (Laws of the Game, metres)
    float outside = max(p.x - L, p.y - W);
    float apron = clamp(1.0 - outside / ${APRON_M.toFixed(1)}, 0.0, 1.0);
    vec3 stripe = mod(floor((at.x + L) / 10.5), 2.0) < 0.5 ? vec3(0.059, 0.153, 0.118) : vec3(0.051, 0.125, 0.098);
    vec3 grass = outside > 0.0 ? vec3(0.043, 0.102, 0.078) : stripe;
    float pool = max(0.0, 1.0 - length(at) / 58.0) * 0.14;  // brightest where the floodlights cross
    grass = mix(grass, vec3(0.627, 0.882, 0.784), pool);

    vec2 spot = vec2(L - 11.0, 0.0);
    float ink = line(box(p, vec2(0.0), halfPitch));
    ink = max(ink, line(box(p, vec2(L - 8.25, 0.0), vec2(8.25, 20.16))));
    ink = max(ink, line(box(p, vec2(L - 2.75, 0.0), vec2(2.75, 9.16))));
    ink = max(ink, line(box(p, vec2(L + 1.0, 0.0), vec2(1.0, 3.66))));
    ink = max(ink, line(length(p) - 9.15));
    ink = max(ink, line(length(p - spot)));
    if (outside < 0.0) ink = max(ink, line(at.x));
    if (p.x < L - 16.5) ink = max(ink, line(length(p - spot) - 9.15));
    if (outside < 0.0) ink = max(ink, line(length(p - halfPitch) - 1.0));

    float alpha = apron * apron * fade;
    colour = vec4(mix(grass, vec3(0.910, 0.929, 0.949), ink * 0.4) * alpha, alpha);
  }`;

const CROWD_VERTEX = `#version 300 es
  uniform mat4 camera; uniform float timeS; uniform float dotPx; layout(location = 0) in vec3 seat; layout(location = 1) in vec2 light; out float bright; out float size;
  void main() {
    bright = light.y > 0.0 ? 0.4 + 0.6 * abs(sin(timeS * 1.6 + light.y)) : light.x;
    size = dotPx * (light.y > 0.0 ? 2.2 : 1.4) + 1.0;
    gl_PointSize = size;
    gl_Position = camera * vec4(seat, 1.0);
  }`;
const CROWD_PIXEL = `#version 300 es
  precision mediump float; uniform float fade; in float bright; in float size; out vec4 colour;
  void main() {  // a small round light with a soft edge, so it glides between pixels as the camera moves
    float a = bright * fade * clamp((0.5 - length(gl_PointCoord - 0.5)) * size, 0.0, 1.0);
    colour = vec4(vec3(0.725, 0.796, 0.878) * a, a);
  }`;

/** The crowd as points of light on the stands around the pitch, a few of them twinkling. Fixed seats (no randomness). */
export function seats(): Float32Array {
  const numbers: number[] = [];
  for (let row = 0; row < SEAT_ROWS; row++) {
    const inRow = 300 + row * 12;
    for (let i = 0; i < inRow; i++) {
      const hash = Math.abs(Math.sin(i * 127.1 + row * 311.7) * 43758.5453) % 1;
      if (hash < 0.45) continue;
      const angle = (i / inRow) * Math.PI * 2;
      numbers.push(Math.cos(angle) * (74 + row * 2.8), Math.sin(angle) * (54 + row * 2.8), 4 + row * 1.9, 0.16 + (hash - 0.45) * 0.8, hash > 0.98 ? hash * 900 : 0);
    }
  }
  return new Float32Array(numbers);
}

/**
 * The film's camera as the 4 × 4 matrix a graphics chip needs, column by column. It puts every point on the same pixel
 * as `camera` in filmScene.ts does, so the dots stand exactly on this grass. Points nearer than 1 m are cut off.
 */
export function cameraMatrix({ eye, right, up, forward, focalPx, centreX, centreY }: View, width: number, height: number): Float32Array {
  const dot = (a: readonly number[], b: readonly number[]) => a[0]! * b[0]! + a[1]! * b[1]! + a[2]! * b[2]!;
  const across = (2 * focalPx) / width;
  const upwards = (2 * focalPx) / height;
  const shiftX = (2 * centreX) / width - 1;
  const shiftY = 1 - (2 * centreY) / height;
  const rows = [
    right.map((r, i) => r * across + forward[i]! * shiftX),
    up.map((u, i) => u * upwards + forward[i]! * shiftY),
    [...forward],
    [...forward],
  ];
  const ends = rows.map((row, i) => -dot(row, eye) - (i === 2 ? 2 : 0)); // the third row only decides what is too near
  return new Float32Array([0, 1, 2].flatMap((column) => rows.map((row) => row[column]!)).concat(ends));
}

export class FilmStadium {
  private readonly ground: WebGLProgram;
  private readonly crowd: WebGLProgram;
  private readonly corners: WebGLVertexArrayObject;
  private readonly stand: WebGLVertexArrayObject;
  private readonly seatCount: number;
  private readonly places = new Map<WebGLProgram, Map<string, WebGLUniformLocation | null>>();
  private readonly parallel: { COMPLETION_STATUS_KHR: number } | null;
  private prepared = false;
  private empty = false;

  /** Null when the browser has no WebGL 2. */
  static create(canvas: HTMLCanvasElement | OffscreenCanvas, lengthM: number, widthM: number): FilmStadium | null {
    const gl = canvas.getContext("webgl2", { alpha: true, premultipliedAlpha: true, antialias: false, depth: false }) as WebGL2RenderingContext | null;
    return gl ? new FilmStadium(gl, lengthM / 2, widthM / 2) : null;
  }

  private constructor(private readonly gl: WebGL2RenderingContext, private readonly halfLengthM: number, private readonly halfWidthM: number) {
    this.parallel = gl.getExtension("KHR_parallel_shader_compile") as { COMPLETION_STATUS_KHR: number } | null;
    this.ground = program(gl, GROUND_VERTEX, GROUND_PIXEL);
    this.crowd = program(gl, CROWD_VERTEX, CROWD_PIXEL);
    this.corners = numbers(gl, new Float32Array([-1, -1, 1, -1, -1, 1, 1, 1]), [2]);
    const crowd = seats();
    this.stand = numbers(gl, crowd, [3, 2]);
    this.seatCount = crowd.length / SEAT_NUMBERS;
    gl.enable(gl.BLEND);
    gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
  }

  /**
   * Whether the graphics chip has finished preparing the two programs. It does that in the background; drawing any
   * earlier would freeze the page until it is done.
   */
  get ready(): boolean {
    const { gl, parallel } = this;
    this.prepared ||= !parallel || [this.ground, this.crowd].every((p) => gl.getProgramParameter(p, parallel.COMPLETION_STATUS_KHR) as boolean);
    return this.prepared;
  }

  /** `fade` is 1 for the match and 0 when another picture is showing; then nothing is drawn at all. */
  draw(view: View, width: number, height: number, ratio: number, timeS: number, fade: number) {
    const { gl } = this;
    fit(gl.canvas, Math.round(width * ratio), Math.round(height * ratio));
    if (fade <= 0.01 && this.empty) return;
    gl.viewport(0, 0, gl.drawingBufferWidth, gl.drawingBufferHeight);
    gl.clear(gl.COLOR_BUFFER_BIT);
    this.empty = fade <= 0.01;
    if (this.empty) return;
    const camera = cameraMatrix(view, width, height);

    gl.useProgram(this.crowd);
    gl.uniformMatrix4fv(this.place(this.crowd, "camera"), false, camera);
    gl.uniform1f(this.place(this.crowd, "timeS"), timeS);
    gl.uniform1f(this.place(this.crowd, "dotPx"), ratio);
    gl.uniform1f(this.place(this.crowd, "fade"), fade);
    gl.bindVertexArray(this.stand);
    gl.drawArrays(gl.POINTS, 0, this.seatCount);

    gl.useProgram(this.ground);
    gl.uniformMatrix4fv(this.place(this.ground, "camera"), false, camera);
    gl.uniform2f(this.place(this.ground, "halfPitch"), this.halfLengthM, this.halfWidthM);
    gl.uniform1f(this.place(this.ground, "linePx"), 1.2 * ratio);
    gl.uniform1f(this.place(this.ground, "fade"), fade);
    gl.bindVertexArray(this.corners);
    gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4);
  }

  /** Gives the graphics chip back. A browser only keeps a few drawings open at once. */
  stop() {
    this.gl.getExtension("WEBGL_lose_context")?.loseContext();
  }

  private place(of: WebGLProgram, name: string): WebGLUniformLocation | null {
    const known = this.places.get(of) ?? new Map<string, WebGLUniformLocation | null>();
    this.places.set(of, known);
    if (!known.has(name)) known.set(name, this.gl.getUniformLocation(of, name));
    return known.get(name) ?? null;
  }
}

function program(gl: WebGL2RenderingContext, vertex: string, pixel: string): WebGLProgram {
  const made = gl.createProgram();
  for (const [type, source] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, pixel]] as const) {
    const shader = gl.createShader(type)!;
    gl.shaderSource(shader, source);
    gl.compileShader(shader);
    // Asking for the result waits for it, so only while developing.
    if (import.meta.env.DEV && !gl.getShaderParameter(shader, gl.COMPILE_STATUS)) console.error(gl.getShaderInfoLog(shader));
    gl.attachShader(made, shader);
  }
  gl.linkProgram(made);
  return made;
}

/** Sends a list of numbers to the graphics chip and says how many belong to each input (location 0, 1, …) of a program. */
function numbers(gl: WebGL2RenderingContext, list: Float32Array, parts: number[]): WebGLVertexArrayObject {
  const layout = gl.createVertexArray();
  gl.bindVertexArray(layout);
  gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer());
  gl.bufferData(gl.ARRAY_BUFFER, list, gl.STATIC_DRAW);
  const size = parts.reduce((sum, count) => sum + count, 0);
  let offset = 0;
  parts.forEach((count, location) => {
    gl.enableVertexAttribArray(location);
    gl.vertexAttribPointer(location, count, gl.FLOAT, false, size * 4, offset * 4);
    offset += count;
  });
  return layout;
}
