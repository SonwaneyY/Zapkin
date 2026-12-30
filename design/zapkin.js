// Zapkin: one flat battery shape and two eyes. Smooth at any size.
// Sizes are in his own units. x is centered on 0, y = 0 is the ground and negative is up.
(() => {
  const EMPTY = '#7a4fc0', FULL = '#ffb431', CAP = '#a88be0', PALE = '#fff6e6', INK = '#24122e';
  const W = 23, H = 28, ROUND = 5, TALL = 31, COLLAR = 5, EYES = -16.2, GAP = 4.7;
  const clamp = (v, a, b) => Math.min(b, Math.max(a, v)), mix = (a, b, t) => a + (b - a) * t;
  const span = (t, a, b) => clamp((t - a) / (b - a), 0, 1);

  // One eye around 0,0. side is -1 or 1, so slanted eyes mirror each other. open goes from 0 to 1.
  function eye(g, mood, side, open) {
    const line = (points, wide = 2.1) => { g.lineWidth = wide; g.lineCap = g.lineJoin = 'round'; g.beginPath(); points(); g.stroke(); };
    if (mood === 'dead') return line(() => { g.moveTo(-1.9, -1.9); g.lineTo(1.9, 1.9); g.moveTo(1.9, -1.9); g.lineTo(-1.9, 1.9); }, 1.9);
    if (mood === 'happy' || mood === 'bliss') return line(() => { g.moveTo(-2.5, 1.1); g.quadraticCurveTo(0, -3.1, 2.5, 1.1); });
    // Half width, top at the inner and outer side, bottom
    if (mood === 'panic') { g.fillStyle = PALE; g.beginPath(); g.arc(0, 0, 3.5, 0, 7); g.fill(); g.fillStyle = INK; g.beginPath(); g.arc(0, 0, 1.15, 0, 7); return g.fill(); }
    if (mood === 'worried') { g.rotate(-side * 0.38); g.beginPath(); g.roundRect(-1.75, -3.1 * Math.max(0.2, open), 3.5, 6.2 * Math.max(0.2, open), 1.75); return g.fill(); }
    const [w, inner, outer, bottom] = { meh: [2.1, -0.9, -0.9, 3.2], cross: [2.2, 0.2, -2.4, 3.1], worried: [1.8, -3.7, -1.9, 2.6], panic: [1.5, -1.5, -1.5, 1.5], beam: [2, -3.8, -3.8, 3.4] }[mood] || [1.9, -3.6, -3.6, 3.6];
    const flat = mood === 'meh' || mood === 'cross', mid = (Math.min(inner, outer) + bottom) / 2, s = Math.max(0.16, open);
    const l = side < 0 ? outer : inner, r = side < 0 ? inner : outer;
    g.save(); g.translate(0, mid * (1 - s)); g.scale(1, s);
    g.beginPath();
    if (flat) { g.moveTo(-w, l); g.lineTo(w, r); } else { g.moveTo(-w, l + w); g.bezierCurveTo(-w, l - w * 0.33, w, r - w * 0.33, w, r + w); }
    g.lineTo(w, bottom - w); g.bezierCurveTo(w, bottom + w * 0.33, -w, bottom + w * 0.33, -w, bottom - w); g.closePath(); g.fill();
    g.restore();
  }

  // o: level, mood, look [x, y] from -1 to 1, open, and how he is squeezed, leaned and sloshed
  function draw(g, o) {
    const { level, mood, look = [0, 0], open = 1, squeeze = 1, lean = 0, shift = 0 } = o, slosh = level >= 95 ? 0 : o.slosh || 0;
    g.save(); g.translate(shift, 0); g.rotate(lean); g.scale(1 / Math.sqrt(squeeze), squeeze);
    g.fillStyle = CAP;
    for (const x of [-8.8, 2.2]) { g.beginPath(); g.roundRect(x, -TALL, 6.6, 7, 1.2); g.fill(); }
    // Body and eyes share one line between empty and full, so his eyes stay easy to see at any level. Full ends at the collar.
    const y = -(H - COLLAR) * clamp(level / 100, 0.07, 1), nx = -Math.sin(slosh) * 40, ny = Math.cos(slosh) * 40;
    const both = (above, below) => { const c = g.createLinearGradient(-nx, y - ny, nx, y + ny); c.addColorStop(0.5, above); c.addColorStop(0.5, below); return c; };
    g.fillStyle = both(EMPTY, FULL); g.beginPath(); g.roundRect(-W / 2, -H, W, H, ROUND); g.fill();
    // The eyes slide over him toward what he looks at
    const ex = look[0] * 3.2, ey = EYES + look[1] * 1.3;
    for (const side of [-1, 1]) {
      const x = ex + side * GAP;
      g.save(); g.translate(x, ey);
      const c = g.createLinearGradient(-nx - x, y - ny - ey, nx - x, y + ny - ey); c.addColorStop(0.5, PALE); c.addColorStop(0.5, INK);
      g.fillStyle = g.strokeStyle = c; eye(g, mood, side, open); g.restore();
    }
    g.restore();
  }
  // What he does while he waits, by mood
  function idle(t, mood, still) {
    if (still) return {};
    const at = t % 3.4, open = at < 0.16 ? Math.abs(at / 0.08 - 1) : 1, s = Math.sin;
    const slosh = 0.05 * s(t * 1.9);
    if (mood === 'panic') return { slosh: 0.12 * s(t * 9), shift: 0.45 * s(t * 46), squeeze: 1 + 0.012 * s(t * 11) };
    if (mood === 'worried') return { open, slosh, lean: 0.03 * s(t * 2.2), squeeze: 0.985 + 0.012 * s(t * 4.4) };
    if (mood === 'happy' || mood === 'bliss') return { slosh, lean: 0.045 * s(t * 2), squeeze: 1 + 0.012 * s(t * 4) };
    if (mood === 'cross') return { slosh, squeeze: 0.97 + 0.012 * s(t * 2.4) };
    return { open, slosh, squeeze: 1 + 0.014 * s(t * 2.4) };
  }

  // One visit: come up, talk, leave. A click ends it with a sword.
  const STAY = 5, THANKS = 1.6, DEATH = 2.2, LEAN = 0.6, ROPE = 20, BAR = '#9a9aa3';
  const TIMES = { windows: { say: 1.3, enter: 1.5, exit: 0.6, bump: 0.5 }, mac: { say: 1.1, enter: 1.4, exit: 0.9, bump: 0.85 } };
  const out = (t) => 1 - (1 - t) ** 3, inOut = (t) => (t < 0.5 ? 4 * t ** 3 : 1 - (2 - 2 * t) ** 3 / 2);
  const settle = (t) => 1 + 2.4 * (t - 1) ** 3 + 1.4 * (t - 1) ** 2; // goes a little too far, then comes back
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');

  class Show {
    constructor(on) { this.on = on; this.phase = 'hidden'; this.time = 0; this.aim = [0, 0]; }
    play(os, level, mood) { Object.assign(this, { os, level, mood, said: false, cut: false, gone: false, look: [0, 0], up: 0 }); this.go('enter'); this.step(0.0001); }
    go(phase) { this.phase = phase; this.e = 0; this.bumped = false; }
    get here() { return this.phase === 'enter' || this.phase === 'hold'; }
    acknowledge() { if (!this.here) return; this.mood = 'happy'; this.go('ack'); this.on.ack(); }
    slash() { if (!this.here) return; this.from = this.pose(); this.go('slain'); this.on.slain(); }
    // y: how far he is from his place, look: where he looks on his own, swing: how the ropes hang (Mac)
    pose() {
      const { e, phase, time } = this, mac = this.os === 'mac', p = { y: 0, swing: 0, ...idle(time, this.mood, reduced.matches) };
      if (reduced.matches) return p;
      const swing = 0.014 * Math.sin(time * 1.7);
      if (phase === 'slain') return { y: mix(this.from.y, 0, out(span(e, 0.12, 0.42))), swing: this.from.swing }; // if caught on the way in, he still ends up in place
      if (phase === 'ack' && e < 1) { const s = Math.abs(Math.sin(e * 6.283)), fade = 1 - e; p.y = -4.5 * s * fade; p.squeeze = 1 + 0.1 * (s - 0.5) * fade; }
      if (!mac && phase === 'enter') {
        const peek = -EYES - 4.6; // sunk until only his eyes show
        p.y = e < 1 ? mix(TALL + 2, peek, out(span(e, 0, 0.3))) : peek * (1 - settle(span(e, 1, 1.35)));
        p.look = e < 0.3 || e >= 0.95 ? [0, 0] : [e < 0.62 ? -1 : 1, 0]; p.lean = 0;
      }
      if (phase === 'exit') { p.open = 1 - span(e, 0, 0.12); p.lean = 0; p.y = mac ? -(ROPE + TALL + 8) * inOut(span(e, 0.05, 0.85)) : (TALL + 2) * inOut(span(e, 0.08, 0.55)); }
      if (mac && phase === 'enter') p.y = -(ROPE + TALL + 8) * (1 - inOut(span(e, 0, 1)));
      if (mac) p.swing = swing + (phase === 'enter' ? 0.05 * Math.exp(-2 * e) * Math.sin(6 * e) : 0);
      return p;
    }
    step(dt) {
      if (this.phase === 'hidden') return;
      this.e += dt; this.time += dt; this.up += dt;
      const m = TIMES[this.os], { on } = this;
      if (this.phase === 'enter' && !this.said && this.e >= m.say) { this.said = true; on.say(); }
      if (this.phase === 'enter' && this.e >= m.enter) this.go('hold');
      if ((this.phase === 'hold' && this.up >= STAY) || (this.phase === 'ack' && this.e >= THANKS)) { this.go('exit'); on.hush(); }
      if (this.phase === 'slain' && !this.cut && this.e >= 0.2) { this.cut = true; on.cut(); }
      if (this.phase === 'slain' && this.e >= DEATH) { this.gone = true; this.go('exit'); if (this.os === 'windows') this.e = m.exit; this.bumped = true; on.hush(); } // Mac still has ropes to pull up
      if (this.phase === 'exit' && !this.bumped && this.e >= m.bump) { this.bumped = true; on.bump(); }
      if (this.phase === 'exit' && this.e >= m.exit) { this.go('hidden'); on.done(); return; }
      const to = this.pose().look || this.aim, near = 1 - Math.exp(-dt * 11);
      this.look = this.look.map((v, i) => mix(v, to[i], near));
    }
    // g is scaled to his units, with 0,0 where he stands when he is all the way out
    paint(g) {
      if (this.phase === 'hidden') return;
      const p = this.pose(), mac = this.os === 'mac';
      g.save();
      if (mac) {
        const top = -ROPE - TALL; g.translate(0, top); g.rotate(p.swing); g.translate(0, -top + p.y);
        g.strokeStyle = g.fillStyle = BAR; g.lineWidth = 0.9; g.beginPath(); for (const x of [-15, 15]) { g.moveTo(x, top - 60); g.lineTo(x, 1); } g.stroke();
        g.beginPath(); g.roundRect(-17.5, 0, 35, 2.6, 1.3); g.fill();
      } else g.translate(0, p.y);
      if (this.phase === 'slain') this.slain(g); else if (!this.gone) draw(g, { ...p, level: this.level, mood: this.mood, look: this.look });
      g.restore();
    }
    // One stroke, a beat where nothing seems to have happened, then the top half slides off and both halves fade
    slain(g) {
      const { e, level } = this, calm = reduced.matches, mid = -8.5, line = (x) => mid - LEAN * x, body = { level, mood: e < 0.12 ? this.mood : 'dead', look: e < 0.12 ? this.look : [0, 0] };
      const slide = calm ? 0 : 9 * span(e, 0.45, 1.15) ** 2, left = 1 - inOut(span(e, 1.05, 1.6));
      if (e < 0.45 || calm) { g.globalAlpha = left; draw(g, body); g.globalAlpha = 1; }
      else if (left > 0) for (const half of [1, -1]) {
        const c = document.createElement('canvas'), k = this.sharp || 6; c.width = c.height = 80 * k; const h = c.getContext('2d'); h.scale(k, k); h.translate(40, 60); // each half fades as one piece
        h.beginPath(); h.moveTo(-40, line(-40)); h.lineTo(40, line(40)); h.lineTo(40, half * 90); h.lineTo(-40, half * 90); h.clip(); draw(h, body);
        g.save(); g.globalAlpha = left; if (half < 0) g.translate(-slide, slide * LEAN); g.drawImage(c, -40, -60, 80, 80); g.restore();
      }
      if (calm) return;
      // The blade: a thin crescent that is gone almost before you see it
      const head = span(e, 0, 0.1), tail = span(e, 0.07, 0.24); if (tail >= 1 || head <= tail) return;
      const edge = (n, w) => { const u = mix(tail, head, n), x = 32 - 64 * u; return [x, line(x) - 5 * Math.sin(Math.PI * u) + 2 + w * Math.sin(Math.PI * n)]; };
      for (const [w, color] of [[2.1, CAP], [1.3, '#ffffff']]) { g.fillStyle = color; g.beginPath(); for (let i = 0; i <= 24; i++) g.lineTo(...edge(i / 24, -w)); for (let i = 24; i >= 0; i--) g.lineTo(...edge(i / 24, w)); g.fill(); }
    }
  }
  window.Zapkin = { draw, eye, idle, Show, TALL, ROPE };
})();
