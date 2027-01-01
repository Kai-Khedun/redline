import { SAMPLES, type Shape } from "./shape";

/** The canvas is this much larger than its box on every side (CSS pixels), so the light can spill out. */
export const ROOM = 40;

const VERTEX = `#version 300 es
in vec2 corner;
void main() { gl_Position = vec4(corner, 0., 1.); }`;

/**
 * One rectangle, one drawing. For each pixel: how far is it from the line, and is it inside the player's range? The
 * range is woven from threads of light that drift slowly. They never leave it: only its two edges say where it ends.
 */
const PIXEL = `#version 300 es
precision highp float;
uniform sampler2D shape;      // row 0: value, low, high, line; row 1: band, out
uniform vec4 plot;            // left, bottom, width, height in pixels
uniform vec2 size;            // of the canvas
uniform vec3 calm, alarm, end; // end: the newest measurement's x, y and whether it is outside
uniform float time, shown, dense, alert, plan; // plan: where the planned days begin
out vec4 light;

const float LAST = ${SAMPLES - 1}.;
const int NEAR = 9; // pieces of the line to look at on each side
const float DASH = 15., GAP = .42; // of a planned line: pixels from one dash to the next, and the share left open
vec4 row(float x, int which) {
  float at = clamp(x, 0., 1.) * LAST;
  int i = int(at);
  return mix(texelFetch(shape, ivec2(i, which), 0), texelFetch(shape, ivec2(min(i + 1, ${SAMPLES - 1}), which), 0), fract(at));
}

void main() {
  vec2 p = (gl_FragCoord.xy - plot.xy) / plot.zw;
  float px = dense / plot.w;
  vec4 a = row(p.x, 0), b = row(p.x, 1);
  float edge = smoothstep(0., 26. * dense / plot.z, p.x) * smoothstep(1. + 8. * dense / plot.z, 1., p.x);
  float arrived = smoothstep(shown, shown - .06, p.x);
  float ribbon = b.x * edge * arrived;

  // The range: v runs from 0 at its lower edge to 1 at its upper edge.
  float tall = max(a.z - a.y, .0001);
  float v = (p.y - a.y) / tall;
  float soft = px * 1.2 / tall;
  float within = smoothstep(-soft, soft, v) * smoothstep(1. + soft, 1. - soft, v);
  float threads = 0.;
  for (int i = 0; i < 4; i++) {
    float n = float(i);
    float drift = sin(p.x * (2.6 + n * 1.3) + time * (.21 + n * .06) + n * 1.9) * (1.5 + n * .35) + sin(p.x * 9. - time * .17 + n) * .3;
    threads += pow(.5 + .5 * cos(v * 6.2832 * (1.1 + n * .55) + drift), 18.) * (.5 - n * .07);
  }
  float passing = exp(-pow((p.x - fract(time * .045) * 1.6 + .3) * 3.4, 2.));
  float edges = exp(-pow((p.y - a.y) / px / .8, 2.)) + exp(-pow((p.y - a.z) / px / .8, 2.));
  float glowing = within * (.085 + threads * (.2 + .3 * passing)) + edges * .3;
  // Light that spills a little past the edges, so the ribbon seems to shine.
  float past = max(a.y - p.y, p.y - a.z) / px;
  glowing += (1. - within) * exp(-max(past, 0.) / 26.) * .07;
  float ahead = smoothstep(plan, plan + .02, p.x);
  vec3 sum = calm * glowing * ribbon * (1. - .35 * ahead);

  // The line: the distance in CSS pixels to its nearest piece, so it is equally thick everywhere and its ends are round.
  vec2 here = p * plot.zw / dense;
  float apart = plot.z / dense / LAST;
  int middle = int(p.x * LAST + .5);
  float away = 1e6, drawn = 0., wrong = 0.;
  vec4 from = texelFetch(shape, ivec2(clamp(middle - NEAR, 0, ${SAMPLES - 1}), 0), 0);
  for (int i = max(middle - NEAR, 0); i < min(middle + NEAR, ${SAMPLES - 1}); i++) {
    vec4 to = texelFetch(shape, ivec2(i + 1, 0), 0);
    float on = min(from.w, to.w);
    if (float(i) / LAST > plan && fract(float(i) * apart / DASH) < GAP) on = 0.;
    if (on > .01) {
      vec2 start = vec2(float(i) * apart, from.x * plot.w / dense), piece = vec2(apart, (to.x - from.x) * plot.w / dense);
      float d = distance(here, start + piece * clamp(dot(here - start, piece) / dot(piece, piece), 0., 1.));
      if (d < away) { away = d; drawn = on; wrong = texelFetch(shape, ivec2(i, 1), 0).y; }
    }
    from = to;
  }
  float reaches = float(NEAR) * apart;
  float halo = smoothstep(reaches, reaches * .4, away);
  vec3 tint = mix(mix(calm, vec3(1.), .72), alarm, wrong);
  sum += tint * drawn * arrived * (smoothstep(1.7, .8, away) + halo * (exp(-away / 5.) * .42 + exp(-away / 18.) * (.13 + .16 * wrong)));

  // The newest measurement glows.
  float reach = length((p - end.xy) * plot.zw) / dense;
  float lit = smoothstep(end.x - .07, end.x, shown);
  vec3 now = mix(calm, alarm, end.z);
  float beat = fract(time * .38);
  sum += now * lit * (smoothstep(7.5, 6.3, reach) + exp(-reach / 13.) * .75 + exp(-reach / 48.) * .3);
  sum += now * lit * alert * smoothstep(1.8, 0., abs(reach - 8. - beat * 26.)) * (1. - beat) * .75;
  sum += vec3(1.) * lit * smoothstep(3.4, 2.2, reach);

  // The light dies out before the canvas ends, so the canvas has no visible edge.
  vec2 border = min(gl_FragCoord.xy, size - gl_FragCoord.xy) / dense;
  sum *= smoothstep(0., ${ROOM}., min(border.x, border.y));

  light = vec4(sum, clamp(max(sum.r, max(sum.g, sum.b)), 0., 1.));
}`;

/** Where the line goes in its box, in CSS pixels. */
export interface Plot { left: number; top: number; width: number; height: number }

const CALM = [0.24, 0.85, 1] as const; // --color-tracking

/** Draws a shape as light with the graphics chip. One of these per canvas. */
export class LineLight {
  private readonly program: WebGLProgram;
  private readonly parallel: { COMPLETION_STATUS_KHR: number } | null;
  private readonly rows = new Float32Array(SAMPLES * 2 * 4);
  private places: Record<string, WebGLUniformLocation | null> | null = null;
  private end: Shape["end"] = { x: 1, y: 0, out: 0 };
  private plan = 2;

  /** Null when the browser has no WebGL 2: the plain drawing stays. */
  static create(canvas: HTMLCanvasElement | OffscreenCanvas): LineLight | null {
    const gl = canvas.getContext("webgl2", { alpha: true, premultipliedAlpha: true, antialias: false, depth: false, powerPreference: "low-power" }) as WebGL2RenderingContext | null;
    return gl ? new LineLight(gl) : null;
  }

  private constructor(private readonly gl: WebGL2RenderingContext) {
    this.parallel = gl.getExtension("KHR_parallel_shader_compile") as { COMPLETION_STATUS_KHR: number } | null;
    this.program = gl.createProgram();
    for (const [type, source] of [[gl.VERTEX_SHADER, VERTEX], [gl.FRAGMENT_SHADER, PIXEL]] as const) {
      const shader = gl.createShader(type)!;
      gl.shaderSource(shader, source);
      gl.compileShader(shader);
      if (import.meta.env.DEV && !gl.getShaderParameter(shader, gl.COMPILE_STATUS)) console.error(gl.getShaderInfoLog(shader));
      gl.attachShader(this.program, shader);
    }
    gl.bindAttribLocation(this.program, 0, "corner");
    gl.linkProgram(this.program);

    gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer());
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 1, -1, -1, 1, 1, 1]), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0);
    gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
    gl.bindTexture(gl.TEXTURE_2D, gl.createTexture());
    for (const [name, value] of [[gl.TEXTURE_MIN_FILTER, gl.NEAREST], [gl.TEXTURE_MAG_FILTER, gl.NEAREST], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]] as const) {
      gl.texParameteri(gl.TEXTURE_2D, name, value);
    }
  }

  /** True once the graphics chip has prepared the program. Drawing before that would make the page wait. */
  get ready(): boolean {
    if (this.places) return true;
    const { gl, program, parallel } = this;
    if (gl.isContextLost() || (parallel && !gl.getProgramParameter(program, parallel.COMPLETION_STATUS_KHR))) return false;
    this.places = Object.fromEntries(["plot", "size", "calm", "alarm", "end", "time", "shown", "dense", "alert", "plan"].map((name) => [name, gl.getUniformLocation(program, name)]));
    return true;
  }

  /** Sends a shape to the graphics chip. Only needed when it changes. */
  load(shape: Shape): void {
    this.end = shape.end;
    this.plan = shape.plan;
    for (let i = 0; i < SAMPLES; i++) {
      this.rows.set([shape.value[i]!, shape.low[i]!, shape.high[i]!, shape.line[i]!], i * 4);
      this.rows.set([shape.band[i]!, shape.out[i]!, 0, 0], (SAMPLES + i) * 4);
    }
    this.gl.texImage2D(this.gl.TEXTURE_2D, 0, this.gl.RGBA32F, SAMPLES, 2, 0, this.gl.RGBA, this.gl.FLOAT, this.rows);
  }

  /**
   * @param box the size of the canvas, in CSS pixels
   * @param plot where the line goes
   * @param dense device pixels per CSS pixel
   * @param look seconds passed, how much of the line has arrived (0 to 1.06), the colour outside the range, and whether today beats
   */
  draw(box: { width: number; height: number }, plot: Plot, dense: number, look: { time: number; shown: number; alarm: readonly [number, number, number]; alert: boolean }): void {
    const { gl, places } = this;
    if (!places) return;
    const width = Math.round(box.width * dense);
    const height = Math.round(box.height * dense);
    fit(gl.canvas, width, height);
    gl.viewport(0, 0, width, height);
    gl.useProgram(this.program);
    gl.uniform4f(places["plot"]!, (plot.left + ROOM) * dense, height - (plot.top + plot.height + ROOM) * dense, plot.width * dense, plot.height * dense);
    gl.uniform2f(places["size"]!, width, height);
    gl.uniform3f(places["calm"]!, ...CALM);
    gl.uniform3f(places["alarm"]!, ...look.alarm);
    gl.uniform3f(places["end"]!, this.end.x, this.end.y, this.end.out);
    gl.uniform1f(places["time"]!, look.time);
    gl.uniform1f(places["shown"]!, look.shown);
    gl.uniform1f(places["dense"]!, dense);
    gl.uniform1f(places["alert"]!, look.alert ? 1 : 0);
    gl.uniform1f(places["plan"]!, this.plan);
    gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4);
  }

  /** Gives the graphics chip back. A browser only keeps a few drawings open at once. */
  stop(): void {
    this.gl.getExtension("WEBGL_lose_context")?.loseContext();
  }
}

/** Only when the size changed: setting it also wipes the canvas. */
export function fit(canvas: HTMLCanvasElement | OffscreenCanvas, width: number, height: number): void {
  if (canvas.width !== width) canvas.width = width;
  if (canvas.height !== height) canvas.height = height;
}
