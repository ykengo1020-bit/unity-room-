// BGM と効果音（素材ファイルなし。WebAudio でその場で合成する）と、設定（音・方眼）
(function () {
  'use strict';
  const KEY = { bgm: 'ishin_bgm', se: 'ishin_se', grid: 'ishin_grid' };
  const get = k => { try { const v = localStorage.getItem(k); return v === null ? true : v === '1'; } catch (e) { return true; } };
  const put = (k, v) => { try { localStorage.setItem(k, v ? '1' : '0'); } catch (e) {} };
  const S = { bgm: get(KEY.bgm), se: get(KEY.se), grid: get(KEY.grid), playing: false };
  let ctx = null, master = null, seBus = null, bgmBus = null, started = false;

  const hz = m => 440 * Math.pow(2, (m - 69) / 12);

  function init() {
    if (ctx) return;
    const AC = window.AudioContext || window.webkitAudioContext;
    if (!AC) return;
    ctx = new AC();
    master = ctx.createGain(); master.gain.value = 0.9; master.connect(ctx.destination);
    seBus = ctx.createGain(); seBus.gain.value = 0.8; seBus.connect(master);
    bgmBus = ctx.createGain(); bgmBus.gain.value = 0; bgmBus.connect(master);
  }
  function unlock() {
    init();
    if (!ctx) return;
    if (ctx.state === 'suspended') ctx.resume();
    if (!started) { started = true; startBgm(); }
  }
  ['pointerdown', 'keydown', 'touchstart'].forEach(ev => window.addEventListener(ev, unlock, { passive: true }));

  // ---- 楽器 ----
  function tone(bus, t, f, dur, vol, type, atk, dec) {
    const o = ctx.createOscillator(), g = ctx.createGain();
    o.type = type; o.frequency.value = f;
    g.gain.setValueAtTime(0.0001, t);
    g.gain.linearRampToValueAtTime(vol, t + (atk || 0.004));
    g.gain.exponentialRampToValueAtTime(0.0001, t + dur);
    o.connect(g); g.connect(bus);
    o.start(t); o.stop(t + dur + 0.05);
  }
  const pluck = (bus, t, f, vol, dur) => { tone(bus, t, f, dur || 0.5, vol, 'triangle', 0.003); tone(bus, t, f * 2, (dur || 0.5) * 0.5, vol * 0.3, 'sine', 0.003); };
  const bell = (bus, t, f, vol, dur) => { tone(bus, t, f, dur || 0.9, vol, 'sine', 0.002); tone(bus, t, f * 2.01, (dur || 0.9) * 0.55, vol * 0.3, 'sine', 0.002); tone(bus, t, f * 3.99, (dur || 0.9) * 0.3, vol * 0.1, 'sine', 0.002); };
  const soft = (bus, t, f, vol, dur) => { tone(bus, t, f, dur || 0.5, vol, 'triangle', 0.006); };
  function noise(bus, t, dur, vol, hp) {
    const n = Math.floor(ctx.sampleRate * dur), buf = ctx.createBuffer(1, n, ctx.sampleRate), d = buf.getChannelData(0);
    for (let i = 0; i < n; i++) d[i] = Math.random() * 2 - 1;
    const s = ctx.createBufferSource(); s.buffer = buf;
    const f = ctx.createBiquadFilter(); f.type = hp ? 'highpass' : 'bandpass'; f.frequency.value = hp || 1500;
    const g = ctx.createGain(); g.gain.setValueAtTime(vol, t); g.gain.exponentialRampToValueAtTime(0.0001, t + dur);
    s.connect(f); f.connect(g); g.connect(bus); s.start(t);
  }
  function kick(bus, t, vol) {
    const o = ctx.createOscillator(), g = ctx.createGain();
    o.frequency.setValueAtTime(150, t); o.frequency.exponentialRampToValueAtTime(45, t + 0.12);
    g.gain.setValueAtTime(vol, t); g.gain.exponentialRampToValueAtTime(0.0001, t + 0.25);
    o.connect(g); g.connect(bus); o.start(t); o.stop(t + 0.3);
  }

  // ---- 効果音 ----
  function se(fn) { if (!S.se) return; unlock(); if (!ctx || ctx.state === 'closed') return; try { fn(ctx.currentTime + 0.01, seBus); } catch (e) {} }
  const SE = {
    click: () => se((t, b) => pluck(b, t, 1318.5, 0.25, 0.08)),
    toggle: () => se((t, b) => { pluck(b, t, 880, 0.22, 0.12); pluck(b, t + 0.05, 1174.7, 0.2, 0.12); }),
    tick: () => se((t, b) => pluck(b, t, 1760, 0.2, 0.07)),
    submit: () => se((t, b) => { bell(b, t, hz(79), 0.22, 0.4); bell(b, t + 0.09, hz(84), 0.25, 0.5); }),
    start: () => se((t, b) => [72, 76, 79, 84].forEach((m, i) => bell(b, t + i * 0.11, hz(m), 0.25, 0.6))),
    reveal: () => se((t, b) => { noise(b, t, 0.38, 0.22); bell(b, t + 0.34, hz(88), 0.25, 0.6); bell(b, t + 0.34, hz(83), 0.15, 0.6); }),
    ok: () => se((t, b) => [72, 76, 79].forEach((m, i) => bell(b, t + i * 0.08, hz(m), 0.25, 0.5))),
    ng: () => se((t, b) => [67, 64, 60].forEach((m, i) => soft(b, t + i * 0.13, hz(m), 0.2, 0.45))),
    bonus: () => se((t, b) => { [72, 76, 79, 84, 88].forEach((m, i) => bell(b, t + i * 0.09, hz(m), 0.25, 0.8)); [72, 76, 79, 84].forEach(m => bell(b, t + 0.55, hz(m), 0.18, 1.1)); soft(b, t + 0.55, hz(48), 0.3, 1.0); }),
    final: () => se((t, b) => { [67, 72, 76, 79, 84, 79, 84, 88].forEach((m, i) => bell(b, t + i * 0.13, hz(m), 0.23, 0.8)); [72, 76, 79, 84, 88].forEach(m => bell(b, t + 1.1, hz(m), 0.17, 1.4)); soft(b, t + 1.1, hz(48), 0.3, 1.4); }),
  };

  // ---- BGM（8 小節ループ。C → G → Am → F） ----
  const ROOTS = [48, 43, 45, 41], CHORDS = [[0, 4, 7], [0, 4, 7], [0, 3, 7], [0, 4, 7]], PENT = [0, 2, 4, 7, 9];
  const MEL = [[4, -1, 2, 3, 4, -1, 2, -1], [3, -1, 1, 2, 3, -1, 4, -1], [2, -1, 0, 1, 2, -1, 1, -1], [3, 4, 3, 2, 1, -1, 0, -1]];
  let nextBar = 0, barIdx = 0, timer = null;

  function scheduleBar(t0, bar, lively) {
    const bpm = lively ? 116 : 88, beat = 60 / bpm, barLen = beat * 4;
    const ci = bar % 4, root = ROOTS[ci], b = bgmBus;
    const pv = lively ? 0.05 : 0.065;
    CHORDS[ci].forEach(iv => tone(b, t0, hz(root + 12 + iv), barLen * 1.02, pv, 'sine', 0.35));
    soft(b, t0, hz(root), 0.22, barLen / 2);
    soft(b, t0 + beat * 2, hz(root), 0.16, barLen / 2);
    if (lively) { soft(b, t0 + beat, hz(root), 0.1, 0.4); soft(b, t0 + beat * 3, hz(root + 7), 0.1, 0.4); }
    for (let i = 0; i < 8; i++) pluck(b, t0 + i * beat / 2, hz(root + CHORDS[ci][(i % 4 === 3 ? 1 : i % 3)] + 24), lively ? 0.09 : 0.07, 0.4);
    for (let i = 0; i < 8; i++) {
      const m = MEL[ci][i]; if (m < 0) continue; if (!lively && i % 2 === 1) continue;
      const deg = m + (bar >= 4 ? 1 : 0);
      bell(b, t0 + i * beat / 2, hz(72 + PENT[deg % 5] + (deg >= 5 ? 12 : 0) + (ci === 3 ? -5 : 0)), lively ? 0.1 : 0.08, 0.7);
    }
    if (lively) { for (let i = 0; i < 4; i++) kick(b, t0 + i * beat, 0.35); for (let i = 0; i < 8; i++) noise(b, t0 + i * beat / 2, 0.04, i % 2 ? 0.05 : 0.025, 6000); }
    else { kick(b, t0, 0.22); kick(b, t0 + beat * 2, 0.18); for (let i = 1; i < 8; i += 2) noise(b, t0 + i * beat / 2, 0.04, 0.02, 6000); }
    return barLen;
  }
  function startBgm() {
    if (!ctx || timer) return;
    nextBar = ctx.currentTime + 0.1; barIdx = 0;
    timer = setInterval(() => {
      if (!ctx) return;
      while (nextBar < ctx.currentTime + 1.2) { nextBar += scheduleBar(nextBar, barIdx % 8, S.playing); barIdx++; }
      const target = S.bgm ? (S.playing ? 0.9 : 0.8) : 0;
      bgmBus.gain.setTargetAtTime(target, ctx.currentTime, 0.4);
    }, 120);
  }

  window.Sfx = Object.assign({
    settings: S,
    setPlaying(p) { S.playing = !!p; },
    setBgm(v) { S.bgm = v; put(KEY.bgm, v); unlock(); },
    setSe(v) { S.se = v; put(KEY.se, v); },
    setGrid(v) { S.grid = v; put(KEY.grid, v); document.body.classList.toggle('nogrid', !v); },
  }, SE);
  document.addEventListener('DOMContentLoaded', () => document.body.classList.toggle('nogrid', !S.grid));
  if (document.body) document.body.classList.toggle('nogrid', !S.grid);
})();
