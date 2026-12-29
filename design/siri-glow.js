// A thin ribbon of light that hugs the screen edge around the charging corner (bottom left), in the battery's purple and orange.
// It spreads equally far up and across and takes two slow breaths while the character is up, then is gone.
(() => {
  const LENGTH = 5, PULSES = 2, SHARE = 0.26; // SHARE: reach along each edge, as a part of the screen's average side
  const FRAG = `precision highp float;
  uniform float dpr, reach, swell, power, t;
  float hash(vec2 p){ return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
  float noise(vec2 p){ vec2 i = floor(p), f = fract(p); f = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
  // Purple and orange only, blended in linear light so the change between them stays clean
  vec3 hue(float x){
    vec3 purple = vec3(0.50, 0.27, 0.92), orange = vec3(1.00, 0.62, 0.14);
    return sqrt(mix(purple * purple, orange * orange, smoothstep(0.15, 0.85, 0.5 + 0.5 * cos(6.2832 * x))));
  }
  // Light from one edge: x bright rim, y colored body, z wide bloom. d = distance from it, w = local thickness
  vec3 edge(float d, float w){ return vec3(exp(-d / 1.6), exp(-pow(d / (10.0 * w), 1.3)), exp(-pow(d / (32.0 * w), 1.3))); }
  void main(){
    vec2 p = gl_FragCoord.xy / dpr;
    float side = (p.x - p.y) / reach;                  // -1 at the top end, 0 in the corner, 1 at the right end
    float far = clamp(length(p) / (reach * mix(0.6, 1.0, swell)), 0.0, 1.0);
    float ends = pow(1.0 - far * far, 2.0);
    float flow = noise(vec2(side * 1.8 + t * 0.22, t * 0.18));
    float wide = mix(0.65, 1.0, swell) * (0.75 + 0.5 * flow) * (0.5 + 0.5 * ends);
    // The two edges add up like real light, so the corner rounds itself off
    vec3 light = 1.0 - (1.0 - edge(p.x, wide)) * (1.0 - edge(p.y, wide));
    float bend = exp(-pow(length(p) / (58.0 * wide), 2.0)); // fills the inside of the corner so the inner edge curves
    light.yz = 1.0 - (1.0 - light.yz) * (1.0 - vec2(0.5, 0.75) * bend);
    vec3 col = hue(side * 0.3 + 0.2 + t * 0.06 + 0.12 * flow);
    col = mix(col, vec3(1.0), 0.42 * light.x + 0.06 * light.y);
    float alpha = 1.0 - (1.0 - 0.85 * light.x) * (1.0 - 0.7 * light.y) * (1.0 - 0.46 * light.z);
    alpha *= ends * power;
    alpha = clamp(alpha + (hash(gl_FragCoord.xy) - 0.5) / 128.0 * step(0.004, alpha), 0.0, 1.0);
    gl_FragColor = vec4(col * alpha, alpha);
  }`;
  class SiriGlow {
    constructor(canvas) {
      this.canvas = canvas; this.e = LENGTH; this.t = 0;
      const gl = this.gl = canvas.getContext('webgl', { premultipliedAlpha: true, alpha: true }); if (!gl) return;
      const prog = gl.createProgram();
      for (const [type, src] of [[gl.VERTEX_SHADER, 'attribute vec2 a; void main(){ gl_Position = vec4(a, 0.0, 1.0); }'], [gl.FRAGMENT_SHADER, FRAG]]) { const s = gl.createShader(type); gl.shaderSource(s, src); gl.compileShader(s); if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) console.error(gl.getShaderInfoLog(s)); gl.attachShader(prog, s); }
      gl.bindAttribLocation(prog, 0, 'a'); gl.linkProgram(prog); gl.useProgram(prog);
      gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
      gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
      this.u = Object.fromEntries(['dpr', 'reach', 'swell', 'power', 't'].map((n) => [n, gl.getUniformLocation(prog, n)]));
    }
    pulse() { this.e = 0; this.t = 5; /* same start every time: purple up the side, orange along the bottom */ this.fade = 1; this.ending = false; }
    get on() { return this.e < LENGTH; }
    stop() { this.ending = true; } // fades from wherever the pulse is, without a jump
    step(dt) {
      const gl = this.gl; if (!gl || (!this.on && this.clear)) return;
      const still = matchMedia('(prefers-reduced-motion: reduce)').matches, dpr = Math.min(devicePixelRatio || 1, 2);
      this.e += dt; this.t += still ? 0 : dt; if (this.ending && (this.fade -= dt / 0.9) <= 0) this.e = LENGTH;
      const side = Math.round((innerWidth + innerHeight) / 2 * SHARE), px = Math.round(side * dpr);
      if (this.canvas.width !== px) { this.canvas.width = this.canvas.height = px; this.canvas.style.width = this.canvas.style.height = side + 'px'; }
      gl.viewport(0, 0, px, px); gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT); this.clear = !this.on; if (!this.on) return;
      const wave = (n) => (1 - Math.cos(2 * Math.PI * n * this.e / LENGTH)) / 2; // starts and ends at rest
      // Eases in, dips gently between the two breaths, and eases out as the character leaves
      const out = wave(PULSES), ease = (x) => { x = Math.min(1, Math.max(0, x)); return x * x * x * (x * (x * 6 - 15) + 10); };
      const whole = ease(this.e / 1.25) * ease((LENGTH - this.e) / 1.25);
      gl.uniform1f(this.u.dpr, dpr); gl.uniform1f(this.u.reach, side); gl.uniform1f(this.u.t, this.t);
      gl.uniform1f(this.u.swell, still ? 0.8 : out); gl.uniform1f(this.u.power, this.fade * (still ? wave(1) : whole * (0.5 + 0.5 * out)));
      gl.drawArrays(gl.TRIANGLES, 0, 3);
    }
  }
  window.SiriGlow = SiriGlow;
})();
