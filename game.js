/* 以心伝心ゲーム
 * GitHub Pages などの静的サイトだけで動くマルチプレイヤーゲーム。
 * 通信は PeerJS (WebRTC)。ホストのブラウザがゲーム状態をすべて管理し、参加者へ同期する。
 */
(() => {
'use strict';

// ===== 設定 =====
const PREFIX = 'ishindenshin-ykg-v1-';      // PeerJS の ID 接頭辞（部屋コードと組み合わせる）
const CODE_CHARS = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
const CODE_LEN = 5;
const MAX_PLAYERS = 8;
const GRACE_MS = 2500;                       // 時間切れ後に自動送信を待つ猶予
const HB_INTERVAL = 3000;                    // 生存確認の間隔
const HB_TIMEOUT = 15000;                    // これだけ応答がなければ切断扱い
const AVATAR_COLORS = ['#ff6f61', '#2bb3a3', '#f5a524', '#8b5cf6', '#3b82f6', '#e2557b', '#22a06b', '#a0704b'];
const PEN_COLORS = ['#2b2b2b', '#e5484d', '#3b82f6', '#22a06b', '#f59e0b', '#8b5cf6'];
const PEN_SIZES = { s: 8, m: 16, l: 30 };    // 1000 分率
const ERASER_SIZE = 60;

// ===== 小道具 =====
const $ = (s, r = document) => r.querySelector(s);
const $$ = (s, r = document) => [...r.querySelectorAll(s)];
const el = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; };
const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
const randStr = (n, chars = CODE_CHARS) => { let s = ''; const a = new Uint32Array(n); crypto.getRandomValues(a); for (const x of a) s += chars[x % chars.length]; return s; };
const store = {
  get(k) { try { return sessionStorage.getItem(k); } catch (e) { return null; } },
  set(k, v) { try { sessionStorage.setItem(k, v); } catch (e) {} },
  del(k) { try { sessionStorage.removeItem(k); } catch (e) {} },
  getL(k) { try { return localStorage.getItem(k); } catch (e) { return null; } },
  setL(k, v) { try { localStorage.setItem(k, v); } catch (e) {} },
};
const params = new URLSearchParams(location.search);
function peerOptions() {
  const o = { debug: 0 };
  // ローカルの PeerServer でテストするとき用: ?peerhost=localhost&peerport=9000
  if (params.get('peerhost')) {
    o.host = params.get('peerhost');
    o.port = +(params.get('peerport') || 9000);
    o.path = params.get('peerpath') || '/';
    o.secure = params.get('peersecure') === '1';
  }
  return o;
}

let clientId = store.get('clientId');
if (!clientId) { clientId = 'c' + randStr(10, 'abcdefghijklmnopqrstuvwxyz0123456789'); store.set('clientId', clientId); }

// ===== 共通状態 =====
let peer = null;
let isHost = false;
let roomCode = null;
let myName = '';
let view = null;            // 画面に表示している公開状態
let hostConn = null;        // 参加者 → ホストの接続
let lastHostSeen = 0;
let joinTimer = null;
let ended = false;

// ホスト専用
let G = null;               // ゲームの全状態
const conns = new Map();    // clientId -> { conn, last }
let revealTimer = null;
let hbTimer = null;

// ===== 画面ユーティリティ =====
function show(id) {
  $$('.screen').forEach(s => s.classList.toggle('hidden', s.id !== id));
}
let toastTimer = null;
function toast(msg) {
  const t = $('#toast'); t.textContent = msg; t.classList.add('show');
  clearTimeout(toastTimer); toastTimer = setTimeout(() => t.classList.remove('show'), 2400);
}
function modal(text, buttons) {
  $('#modal-text').textContent = text;
  const box = $('#modal-btns'); box.innerHTML = '';
  for (const b of buttons) {
    const btn = el('button', 'btn' + (b.primary ? ' primary' : ''), b.label);
    btn.onclick = () => { $('#modal').classList.add('hidden'); b.onClick && b.onClick(); };
    box.appendChild(btn);
  }
  $('#modal').classList.remove('hidden');
}
function avatar(p, idx) {
  const a = el('span', 'avatar', (p.name || '?').slice(0, 1));
  a.style.background = AVATAR_COLORS[(idx >= 0 ? idx : 0) % AVATAR_COLORS.length];
  return a;
}
function playerIndex(id) { return view ? view.players.findIndex(p => p.id === id) : 0; }
function playerById(id) { return view && view.players.find(p => p.id === id); }

// ============================================================
//  ホスト側
// ============================================================
function hostCreate(name, code) {
  isHost = true; ended = false; myName = name;
  roomCode = code || randStr(CODE_LEN);
  setHomeStatus('部屋を作っています…');
  peer = new Peer(PREFIX + roomCode, peerOptions());
  peer.on('open', () => {
    if (!G) G = newGame(name);
    store.set('hostRoom', roomCode);
    hostBroadcast();
    startHeartbeat();
    history.replaceState(null, '', location.pathname + '?room=' + roomCode + keepPeerParams());
  });
  peer.on('connection', onGuestConnection);
  peer.on('disconnected', () => { if (!ended) { try { peer.reconnect(); } catch (e) {} } });
  peer.on('error', err => {
    if (err.type === 'unavailable-id') {          // コードが他の部屋と被った
      peer.destroy(); hostCreate(name); return;
    }
    console.warn(err);
    if (!G) { setHomeStatus('サーバーにつながりませんでした（' + err.type + '）。通信環境を確認してもう一度試してください。'); resetConnection(); }
    else if (err.type === 'network' || err.type === 'server-error') toast('通信が不安定です…');
  });
}

const LIM = { roundsMin: 1, roundsMax: 30, timeMin: 10, timeMax: 180, bringMin: 1, bringMax: 10, mixMin: 0, mixMax: 20, topicLen: 40, noteMax: 200 };
const MODES = {
  random: { icon: '🎲', name: 'ランダム', desc: '誰もお題を知らない。ジャンルの山札から自動で出題' },
  host:   { icon: '✍️', name: 'ホストが出す', desc: 'ホストが毎回お題を書いたり選んだりする' },
  bring:  { icon: '🎁', name: '持ち寄り', desc: 'みんなでお題を出し合い、全部まぜてランダムに出題' },
};

function newGame(hostName) {
  return {
    phase: 'lobby', round: 0, totalRounds: 5, timeLimit: 60, hostPlays: true,
    mode: 'random', genres: [], roundsSetting: 5, bringCount: 3, mixCount: 0,
    brought: {}, deck: [], topicBy: '', topicGenre: '',
    topic: '', example: '', endsAt: 0, participants: [],
    answers: {}, draftJudge: {}, judgments: {}, roundPoints: {}, allBonus: false, history: [],
    hostId: clientId,
    players: [{ id: clientId, name: hostName, score: 0, connected: true, isHost: true }],
  };
}

function onGuestConnection(conn) {
  conn.on('data', d => hostOnData(conn, d));
  conn.on('close', () => hostOnClose(conn));
  conn.on('error', () => hostOnClose(conn));
}

function uniqueName(name, id) {
  let base = (name || 'ななし').slice(0, 10), n = base, i = 2;
  while (G.players.some(p => p.id !== id && p.name === n)) n = base + i++;
  return n;
}

function hostOnData(conn, d) {
  if (!d || typeof d !== 'object') return;
  if (d.t === 'join') {
    const cid = String(d.cid || '').slice(0, 40);
    if (!cid) return;
    let p = G.players.find(x => x.id === cid);
    if (!p && G.players.filter(x => x.connected).length >= MAX_PLAYERS) {
      conn.send({ t: 'error', msg: '部屋がいっぱいです（最大' + MAX_PLAYERS + '人）' });
      setTimeout(() => conn.close(), 500);
      return;
    }
    const old = conns.get(cid);
    conn.cid = cid;
    conns.set(cid, { conn, last: Date.now() });
    if (old && old.conn !== conn) { try { old.conn.close(); } catch (e) {} }   // 同じ人の古い接続を閉じる
    if (p) {
      p.connected = true; p.name = uniqueName(d.name, cid);
      toast(p.name + ' さんが戻ってきました');
    } else {
      p = { id: cid, name: uniqueName(d.name, cid), score: 0, connected: true, isHost: false };
      G.players.push(p);
      toast(p.name + ' さんが参加しました');
    }
    hostBroadcast();
    return;
  }
  const cid = conn.cid;
  if (!cid) return;
  const c = conns.get(cid);
  if (c && c.conn === conn) c.last = Date.now();
  if (d.t === 'answer') hostReceiveAnswer(cid, d.answer);
  else if (d.t === 'topics') hostReceiveTopics(cid, d.list);
  else if (d.t === 'leave') { conn.leaving = true; hostOnClose(conn); try { conn.close(); } catch (e) {} }
}

function hostOnClose(conn) {
  const cid = conn.cid;
  if (!cid) return;
  const c = conns.get(cid);
  if (!c || c.conn !== conn) return;        // 既に新しい接続に置き換わっている
  conns.delete(cid);
  const p = G.players.find(x => x.id === cid);
  if (!p) return;
  if (G.phase === 'lobby' || conn.leaving) {
    if (G.phase === 'lobby') G.players = G.players.filter(x => x.id !== cid);
    else p.connected = false;
    toast(p.name + ' さんが退出しました');
  } else {
    p.connected = false;
    toast(p.name + ' さんの接続が切れました');
  }
  if (G.phase === 'answer') hostCheckAllAnswered();
  if (G.phase === 'collect') hostCheckAllBrought();
  hostBroadcast();
}

function startHeartbeat() {
  clearInterval(hbTimer);
  hbTimer = setInterval(() => {
    const now = Date.now();
    for (const [cid, c] of [...conns]) {
      if (now - c.last > HB_TIMEOUT) { try { c.conn.close(); } catch (e) {} hostOnClose(c.conn); continue; }
      safeSend(c.conn, { t: 'ping' });
    }
  }, HB_INTERVAL);
}

function safeSend(conn, msg) {
  try { if (conn && conn.open) conn.send(msg); } catch (e) { console.warn('send failed', e); }
}

function broughtTotal() { return Object.values(G.brought).reduce((n, l) => n + l.length, 0); }

function publicState() {
  const open = G.phase === 'reveal' || G.phase === 'result';
  const s = {
    phase: G.phase, round: G.round, timeLimit: G.timeLimit,
    totalRounds: G.phase === 'lobby' ? G.roundsSetting : G.totalRounds,
    hostPlays: G.hostPlays, mode: G.mode, genres: G.genres.slice(), roundsSetting: G.roundsSetting,
    bringCount: G.bringCount, mixCount: G.mixCount, broughtTotal: broughtTotal(),
    topic: (G.phase === 'lobby' || G.phase === 'collect') ? '' : G.topic, hostId: G.hostId,
    remaining: G.phase === 'answer' ? Math.max(0, G.endsAt - Date.now()) : 0,
    participants: G.participants.slice(),
    players: G.players.map(p => ({
      id: p.id, name: p.name, score: p.score, connected: p.connected, isHost: p.isHost,
      submitted: G.phase === 'collect' ? !!G.brought[p.id] : !!G.answers[p.id],
    })),
  };
  if (open) { s.answers = G.answers; s.example = G.example; s.topicBy = G.topicBy; s.topicGenre = G.topicGenre; }   // 誰のお題かも公開まで秘密
  if (G.phase === 'result') { s.judgments = G.judgments; s.roundPoints = G.roundPoints; s.allBonus = G.allBonus; }
  if (G.phase === 'final') s.history = G.history;
  return s;
}

function hostBroadcast() {
  if (!G) return;
  const s = publicState();
  for (const c of conns.values()) safeSend(c.conn, { t: 'state', s });
  setView(s);
}

function connectedPlayers() { return G.players.filter(p => p.connected); }

// --- 進行 ---
const rnd = n => Math.floor(Math.random() * n);
function shuffle(a) { for (let i = a.length - 1; i > 0; i--) { const j = rnd(i + 1); [a[i], a[j]] = [a[j], a[i]]; } return a; }
function cleanTopic(t, max) { return String(t == null ? '' : t).replace(/\s+/g, ' ').trim().slice(0, max || LIM.topicLen); }
function genreList() { const T = window.TOPICS || {}; const g = G.genres.filter(c => T[c]); return g.length ? g : Object.keys(T); }
function genreItems(count, used) {
  const T = window.TOPICS || {};
  const cats = genreList();
  const pool = [];
  for (const c of cats) for (const t of T[c]) if (!used.has(t)) pool.push({ topic: t, genre: c, byId: '', byName: '' });
  shuffle(pool);
  const res = pool.slice(0, count);
  const all = [];
  for (const c of cats) for (const t of T[c]) all.push({ topic: t, genre: c, byId: '', byName: '' });
  if (!all.length) all.push({ topic: '好きな飲み物は？', genre: '食べ物', byId: '', byName: '' });
  while (res.length < count) res.push({ ...all[rnd(all.length)] });   // 足りないときは重複を許す
  for (const r of res) used.add(r.topic);
  return res;
}
function resetRound() {
  G.participants = []; G.answers = {}; G.draftJudge = {}; G.judgments = {}; G.roundPoints = {}; G.allBonus = false;
}

function hostStartGame() {
  if (connectedPlayers().length < 2) { toast('2人以上そろうと開始できます'); return; }
  G.players.forEach(p => p.score = 0);
  G.players = G.players.filter(p => p.connected);
  G.history = []; G.brought = {}; G.deck = []; G.round = 0;
  resetRound(); clearTimeout(revealTimer);
  if (G.mode === 'bring') {
    G.phase = 'collect'; G.totalRounds = G.roundsSetting;
    hostBroadcast(); return;
  }
  G.totalRounds = Math.max(1, G.roundsSetting);
  G.round = 1;
  if (G.mode === 'random') { G.deck = genreItems(G.totalRounds, new Set()); hostBeginDeckRound(); }
  else hostGoTopic();
}

// --- 持ち寄り ---
function hostReceiveTopics(pid, list) {
  if (G.phase !== 'collect' || !G.players.some(p => p.id === pid)) return;
  const clean = [...new Set((Array.isArray(list) ? list : []).map(t => cleanTopic(t)).filter(Boolean))].slice(0, G.bringCount);
  if (!clean.length) return;
  G.brought[pid] = clean;
  hostBroadcast();
  hostCheckAllBrought();
}
function hostCheckAllBrought() {
  if (G.phase !== 'collect') return;
  if (connectedPlayers().every(p => G.brought[p.id])) { toast('全員のお題がそろいました！'); hostCloseCollect(); }
}
function hostCloseCollect() {
  if (G.phase !== 'collect') return;
  const items = [], used = new Set();
  for (const [pid, list] of Object.entries(G.brought)) {
    const p = G.players.find(x => x.id === pid);
    for (const t of list) if (!used.has(t)) { used.add(t); items.push({ topic: t, genre: '', byId: pid, byName: p ? p.name : '?' }); }
  }
  items.push(...genreItems(G.mixCount, used));
  shuffle(items);
  let rounds = G.roundsSetting === 0 ? items.length : G.roundsSetting;
  if (rounds <= 0) rounds = 3;
  while (items.length > rounds) {                       // 多すぎる分は、ジャンルのお題から先に外す
    let i = -1;
    for (let k = items.length - 1; k >= 0; k--) if (!items[k].byId) { i = k; break; }
    items.splice(i >= 0 ? i : items.length - 1, 1);
  }
  if (items.length < rounds) {
    for (const x of items) used.add(x.topic);
    items.push(...genreItems(rounds - items.length, used));
    shuffle(items);
  }
  G.deck = items; G.totalRounds = items.length; G.round = 1;
  hostBeginDeckRound();
}
function hostBeginDeckRound() {
  const it = G.deck[Math.min(G.round - 1, G.deck.length - 1)];
  G.topic = it.topic; G.topicBy = it.byName || ''; G.topicGenre = it.genre || ''; G.example = '';
  hostStartAnswering();
}

// --- ホストが出す ---
function hostGoTopic() {
  G.phase = 'topic'; G.topic = randomTopic(); G.example = ''; G.topicBy = ''; G.topicGenre = '';
  resetRound();
  hostBroadcast();
}
function hostStartRound(topic, example) {
  if (G.phase !== 'topic') return;
  const t = cleanTopic(topic);
  if (t) G.topic = t;
  G.topicBy = ''; G.topicGenre = '';
  G.example = cleanTopic(example, 30);
  hostStartAnswering();
}
function hostStartAnswering() {
  const parts = connectedPlayers().filter(p => !p.isHost || G.hostPlays).map(p => p.id);
  if (parts.length === 0) { toast('回答する人がいません'); return; }
  resetRound();
  G.participants = parts;
  G.endsAt = Date.now() + G.timeLimit * 1000;
  G.phase = 'answer';
  clearTimeout(revealTimer);
  revealTimer = setTimeout(hostReveal, G.timeLimit * 1000 + GRACE_MS);
  hostBroadcast();
}
function sanitizeAnswer(a) {
  if (!a || typeof a !== 'object') return { type: 'none' };
  if (a.type === 'text') {
    const t = String(a.text || '').trim().slice(0, 30);
    return t ? { type: 'text', text: t } : { type: 'none' };
  }
  if (a.type === 'draw' && Array.isArray(a.strokes)) {
    const out = []; let total = 0;
    for (const s of a.strokes.slice(0, 1500)) {
      if (!s || !Array.isArray(s.p)) continue;
      const p = [];
      for (let i = 0; i + 1 < s.p.length && total < 60000; i += 2, total += 2) {
        p.push(clamp(Math.round(+s.p[i] || 0), 0, 1000), clamp(Math.round(+s.p[i + 1] || 0), 0, 1000));
      }
      if (!p.length) continue;
      out.push({ c: /^#[0-9a-f]{6}$/i.test(s.c) ? s.c : '#2b2b2b', w: clamp(+s.w || 8, 1, 100), e: s.e ? 1 : 0, p });
    }
    return out.some(s => !s.e) ? { type: 'draw', strokes: out } : { type: 'none' };
  }
  return { type: 'none' };
}
function hostReceiveAnswer(pid, ans) {
  if (G.phase !== 'answer') return;
  if (!G.participants.includes(pid)) return;
  if (G.answers[pid]) return;
  if (Date.now() > G.endsAt + GRACE_MS) return;
  G.answers[pid] = sanitizeAnswer(ans);
  hostBroadcast();
  hostCheckAllAnswered();
}
function hostCheckAllAnswered() {
  if (G.phase !== 'answer') return;
  const waiting = G.participants.filter(id => {
    const p = G.players.find(x => x.id === id);
    return p && p.connected && !G.answers[id];
  });
  if (waiting.length === 0) setTimeout(() => { if (G.phase === 'answer') hostReveal(); }, 400);
}
function hostReveal() {
  if (G.phase !== 'answer') return;
  clearTimeout(revealTimer);
  for (const id of G.participants) if (!G.answers[id]) G.answers[id] = { type: 'none' };
  G.phase = 'reveal'; G.draftJudge = {};
  // 無回答は自動で失敗にしておく（ホストが変更可能）
  for (const id of G.participants) if (G.answers[id].type === 'none') G.draftJudge[id] = false;
  hostBroadcast();
}
function hostJudge(pid, val) {
  if (G.phase !== 'reveal') return;
  G.draftJudge[pid] = val;
  renderReveal();
}
function hostConfirm() {
  if (G.phase !== 'reveal') return;
  const ids = G.participants;
  if (!ids.every(id => typeof G.draftJudge[id] === 'boolean')) { toast('全員に「成功」か「失敗」を付けてください'); return; }
  const all = ids.length >= 2 && ids.every(id => G.draftJudge[id] === true);
  G.judgments = {}; G.roundPoints = {};
  for (const id of ids) {
    const ok = G.draftJudge[id] === true;
    const pts = (ok ? 1 : 0) + (all ? 2 : 0);
    G.judgments[id] = ok; G.roundPoints[id] = pts;
    const p = G.players.find(x => x.id === id); if (p) p.score += pts;
  }
  G.allBonus = all;
  G.history.push({
    round: G.round, topic: G.topic, example: G.example, allBonus: all, topicBy: G.topicBy, topicGenre: G.topicGenre,
    entries: ids.map(id => { const p = G.players.find(x => x.id === id); return { id, name: p ? p.name : '?', answer: G.answers[id], correct: G.judgments[id] }; }),
  });
  G.phase = 'result';
  hostBroadcast();
}
function hostNext() {
  if (G.phase !== 'result') return;
  if (G.round >= G.totalRounds) { G.phase = 'final'; hostBroadcast(); return; }
  G.round++;
  if (G.mode === 'host') hostGoTopic();
  else hostBeginDeckRound();
}
function hostRematch() {
  if (G.phase !== 'final') return;
  hostStartGame();
}
function hostToLobby() {
  G.players = G.players.filter(p => p.connected);
  G.players.forEach(p => p.score = 0);
  G.history = []; G.brought = {}; G.deck = []; G.round = 0; G.phase = 'lobby';
  resetRound(); clearTimeout(revealTimer);
  hostBroadcast();
}

function randomTopic(avoid) {
  const T = window.TOPICS || {};
  let list = genreList().flatMap(c => T[c] || []);
  if (!list.length) list = ['好きな飲み物は？'];
  const used = new Set((G && G.history || []).map(h => h.topic));
  let pool = list.filter(t => !used.has(t) && t !== avoid);
  if (!pool.length) pool = list.filter(t => t !== avoid);
  if (!pool.length) pool = list;
  return pool[rnd(pool.length)];
}

// ============================================================
//  参加者側
// ============================================================
function guestJoin(code, name) {
  isHost = false; ended = false; myName = name; roomCode = code;
  setHomeStatus('部屋に接続しています…');
  peer = new Peer(peerOptions());
  clearTimeout(joinTimer);
  joinTimer = setTimeout(() => {
    if (!view) { setHomeStatus('部屋に接続できませんでした。コードを確認してもう一度試してください。'); resetConnection(); }
  }, 15000);
  peer.on('open', () => {
    hostConn = peer.connect(PREFIX + code, { reliable: true });
    hostConn.on('open', () => {
      hostConn.send({ t: 'join', name, cid: clientId });
      lastHostSeen = Date.now();
    });
    hostConn.on('data', guestOnData);
    hostConn.on('close', () => onHostLost());
    hostConn.on('error', () => onHostLost());
  });
  peer.on('disconnected', () => { if (!ended) { try { peer.reconnect(); } catch (e) {} } });
  peer.on('error', err => {
    console.warn(err);
    if (!view) {
      clearTimeout(joinTimer);
      setHomeStatus(err.type === 'peer-unavailable' ? '部屋が見つかりません。コードを確認してください。' : 'つながりませんでした（' + err.type + '）');
      resetConnection();
    }
  });
}

function guestOnData(d) {
  if (!d || typeof d !== 'object') return;
  lastHostSeen = Date.now();
  if (d.t === 'state') {
    if (!view) { clearTimeout(joinTimer); store.set('guestRoom', roomCode); history.replaceState(null, '', location.pathname + '?room=' + roomCode + keepPeerParams()); }
    setView(d.s);
  } else if (d.t === 'ping') {
    safeSend(hostConn, { t: 'pong' });
  } else if (d.t === 'error') {
    setHomeStatus(d.msg); resetConnection(); show('s-home'); $('#topbar').classList.add('hidden');
  } else if (d.t === 'ended') {
    ended = true;
    modal('ホストが部屋を閉じました。', [{ label: 'ホームへ', primary: true, onClick: goHome }]);
  }
}

function onHostLost() {
  if (ended || isHost || !view) return;
  ended = true;
  modal('ホストとの接続が切れました。', [
    { label: 'もう一度つなぐ', primary: true, onClick: () => { const c = roomCode, n = myName; resetConnection(); guestJoin(c, n); } },
    { label: 'ホームへ', onClick: goHome },
  ]);
}

setInterval(() => {
  if (!isHost && view && !ended && hostConn && Date.now() - lastHostSeen > HB_TIMEOUT) {
    try { hostConn.close(); } catch (e) {}
    onHostLost();
  }
}, 2000);

function sendAnswer(ans) {
  if (isHost) hostReceiveAnswer(clientId, ans);
  else safeSend(hostConn, { t: 'answer', answer: ans });
}

// ============================================================
//  画面描画
// ============================================================
function setView(s) {
  view = s;
  view.receivedAt = Date.now();
  render();
}

let lastPhaseSfx = null, lastTickSec = -1;
function phaseSfx() {
  Sfx.setPlaying(view.phase === 'answer');
  if (view.phase === lastPhaseSfx) return;
  lastPhaseSfx = view.phase;
  if (view.phase === 'answer') { Sfx.start(); lastTickSec = -1; }
  else if (view.phase === 'reveal') Sfx.reveal();
  else if (view.phase === 'result') {
    if (view.allBonus) Sfx.bonus();
    else if (view.judgments && clientId in view.judgments) (view.judgments[clientId] ? Sfx.ok() : Sfx.ng());
  } else if (view.phase === 'final') Sfx.final();
}

function render() {
  if (!view) return;
  phaseSfx();
  $('#topbar').classList.remove('hidden');
  $('#tb-code').textContent = roomCode;
  const me = playerById(clientId);
  $('#tb-me').textContent = (me ? me.name : myName) + (isHost ? '（ホスト）' : '');
  switch (view.phase) {
    case 'lobby': show('s-lobby'); renderLobby(); break;
    case 'collect': show('s-collect'); renderCollect(); break;
    case 'topic': show('s-topic'); renderTopic(); break;
    case 'answer': show('s-answer'); renderAnswer(); break;
    case 'reveal': show('s-reveal'); renderReveal(); break;
    case 'result': show('s-result'); renderResult(); break;
    case 'final': show('s-final'); renderFinal(); break;
  }
}

function renderPlayerList(ul, opts = {}) {
  ul.innerHTML = '';
  view.players.forEach((p, i) => {
    const li = el('li');
    li.appendChild(avatar(p, i));
    const nm = el('span', null, p.name); nm.style.flex = '1'; li.appendChild(nm);
    if (p.isHost) li.appendChild(el('span', 'tag', 'ホスト'));
    if (p.id === clientId) li.appendChild(el('span', 'tag me', 'あなた'));
    if (!p.connected) li.appendChild(el('span', 'tag off', '切断'));
    ul.appendChild(li);
  });
}

function renderScores(ul, gains) {
  ul.innerHTML = '';
  const arr = view.players.map((p, i) => ({ p, i })).sort((a, b) => b.p.score - a.p.score);
  for (const { p, i } of arr) {
    const li = el('li');
    li.appendChild(avatar(p, i));
    li.appendChild(el('span', 'nm', p.name + (p.connected ? '' : '（切断）')));
    if (gains && gains[p.id]) li.appendChild(el('span', 'gain', '+' + gains[p.id]));
    li.appendChild(el('span', 'sc', p.score + '点'));
    ul.appendChild(li);
  }
}

function roundsLabel(v, mode) { return v === 0 && mode === 'bring' ? 'ぜんぶ' : v + '回'; }
function genresLabel(g) { return g && g.length ? g.join('・') : 'すべてのジャンル'; }
function rulesText() {
  const m = MODES[view.mode] || MODES.random;
  let t = m.icon + m.name + '・' + (view.mode === 'bring' && view.roundsSetting === 0 ? 'お題ぜんぶ' : view.totalRounds + 'ラウンド') + '・' + view.timeLimit + '秒・' + genresLabel(view.genres);
  if (view.mode === 'bring') t += '・ひとり' + view.bringCount + '個持ち寄り' + (view.mixCount ? '＋ジャンルのお題' + view.mixCount + '個' : '');
  t += view.hostPlays ? '・ホストも回答' : '・ホストは判定のみ';
  return t;
}

// --- 待機室 ---
function renderLobby() {
  $('#lobby-code').textContent = roomCode;
  $('#lobby-count').textContent = '（' + view.players.filter(p => p.connected).length + '/' + MAX_PLAYERS + '人）';
  renderPlayerList($('#lobby-players'));
  $('#lobby-settings').classList.toggle('hidden', !isHost);
  $('#lobby-wait').classList.toggle('hidden', isHost);
  $('#lobby-rules').textContent = 'ルール：' + rulesText();
  if (isHost) {
    renderModes();
    renderGenreChips($('#genre-chips'));
    syncDials();
    $('#set-hostplays').checked = G.hostPlays;
    const enough = view.players.filter(p => p.connected).length >= 2;
    $('#btn-start').disabled = !enough;
    $('#btn-start').textContent = enough ? 'ゲーム開始' : 'あと1人以上まっています…';
  }
}

function renderModes() {
  const box = $('#mode-list'); box.innerHTML = '';
  for (const [k, m] of Object.entries(MODES)) {
    const b = el('button', 'mode' + (G.mode === k ? ' on' : ''));
    b.appendChild(el('span', 'ic', m.icon));
    const d = el('span'); d.appendChild(el('b', null, m.name)); d.appendChild(el('small', null, m.desc));
    b.appendChild(d);
    b.onclick = () => hostSetMode(k);
    box.appendChild(b);
  }
}
function renderGenreChips(box) {
  box.innerHTML = '';
  for (const c of Object.keys(window.TOPICS || {})) {
    const b = el('button', 'genre' + (G.genres.includes(c) ? ' on' : ''), c);
    b.onclick = () => hostToggleGenre(c);
    box.appendChild(b);
  }
}
function hostSetMode(m) {
  if (G.phase !== 'lobby' || !MODES[m]) return;
  G.mode = m;
  if (m !== 'bring' && G.roundsSetting === 0) G.roundsSetting = 5;
  hostBroadcast();
}
function hostToggleGenre(c) {
  if (G.phase !== 'lobby' && G.phase !== 'topic') return;
  const i = G.genres.indexOf(c);
  if (i >= 0) G.genres.splice(i, 1); else G.genres.push(c);
  if (G.phase === 'topic') G.topic = randomTopic(G.topic);
  hostBroadcast();
}

// --- ダイヤル ---
const dials = {};
function moodTime(v) { return v <= 20 ? '⚡ ひらめき勝負' : v <= 45 ? '🏃 さくっと' : v <= 90 ? '☕ ふつう' : v <= 135 ? '🤔 じっくり' : '🌿 ゆったり'; }
function moodRounds(v, mode) { return v === 0 && mode === 'bring' ? '🎁 お題ぜんぶ！' : v <= 3 ? '⚡ ちょっとだけ' : v <= 7 ? '☕ ほどよく' : v <= 15 ? '🔥 がっつり' : '🏆 とことん'; }
function moodBring(v) { return v <= 1 ? '🎯 ひとつだけ' : v <= 3 ? '☕ ほどよく' : v <= 6 ? '🔥 たっぷり' : '🎪 お祭り'; }
function moodMix(v) { return v === 0 ? '持ち寄りだけ' : v <= 3 ? '🍀 ちょっと追加' : v <= 8 ? '🎲 まぜまぜ' : '🌈 おまかせ多め'; }

function makeDial(o) {
  const NS = 'http://www.w3.org/2000/svg';
  const box = el('div', 'dial');
  box.appendChild(el('div', 'd-title', o.title));
  const svg = document.createElementNS(NS, 'svg');
  svg.setAttribute('viewBox', '0 0 120 120');
  const mk = (t, a) => { const e = document.createElementNS(NS, t); for (const k in a) e.setAttribute(k, a[k]); svg.appendChild(e); return e; };
  const C = 60, R = 46, A0 = 135, SW = 270;
  const pt = deg => [C + R * Math.cos(deg * Math.PI / 180), C + R * Math.sin(deg * Math.PI / 180)];
  const arc = (from, to) => { const [x1, y1] = pt(from), [x2, y2] = pt(to); return 'M' + x1 + ' ' + y1 + ' A' + R + ' ' + R + ' 0 ' + ((to - from) > 180 ? 1 : 0) + ' 1 ' + x2 + ' ' + y2; };
  mk('path', { class: 'd-track', d: arc(A0, A0 + SW) });
  const val = mk('path', { class: 'd-val', d: '' });
  const knob = mk('circle', { class: 'd-knob', r: 8 });
  const num = mk('text', { class: 'd-num', x: C, y: C + 8 });
  const unit = mk('text', { class: 'd-unit', x: C, y: C + 26 });
  box.appendChild(svg);
  const mood = el('div', 'd-mood'); box.appendChild(mood);
  const btns = el('div', 'd-btns');
  const minus = el('button', null, '−'), plus = el('button', null, '＋');
  btns.append(minus, plus); box.appendChild(btns);

  const d = { el: box, min: o.min, max: o.max, v: o.min };
  const snap = x => clamp(Math.round(x / o.step) * o.step, d.min, d.max);
  d.draw = () => {
    const f = d.max > d.min ? (d.v - d.min) / (d.max - d.min) : 0;
    const ang = A0 + SW * f;
    val.setAttribute('d', f > 0.002 ? arc(A0, ang) : '');
    const [kx, ky] = pt(ang); knob.setAttribute('cx', kx); knob.setAttribute('cy', ky);
    num.textContent = o.format ? o.format(d.v) : String(d.v);
    num.style.fontSize = /^\d+$/.test(num.textContent) ? '' : '22px';
    unit.textContent = o.unit || '';
    mood.textContent = o.mood ? o.mood(d.v) : '';
  };
  d.set = v => { d.v = snap(v); d.draw(); };
  d.setRange = (mn, mx) => { d.min = mn; d.max = mx; d.v = snap(d.v); d.draw(); };
  const change = v => { const nv = snap(v); if (nv !== d.v) { d.v = nv; d.draw(); o.onChange(nv); } };
  minus.onclick = () => change(d.v - o.step);
  plus.onclick = () => change(d.v + o.step);
  let drag = false;
  const fromEvent = e => {
    const r = svg.getBoundingClientRect();
    const x = e.clientX - (r.left + r.width / 2), y = e.clientY - (r.top + r.height / 2);
    let deg = Math.atan2(y, x) * 180 / Math.PI; if (deg < 0) deg += 360;
    let rel = (deg - A0 + 360) % 360;
    if (rel > SW) rel = rel > SW + (360 - SW) / 2 ? 0 : SW;       // 下の隙間は近いほうの端へ
    change(d.min + (d.max - d.min) * rel / SW);
  };
  svg.addEventListener('pointerdown', e => { drag = true; try { svg.setPointerCapture(e.pointerId); } catch (_) {} fromEvent(e); e.preventDefault(); });
  svg.addEventListener('pointermove', e => { if (drag) fromEvent(e); });
  const up = () => { drag = false; };
  svg.addEventListener('pointerup', up); svg.addEventListener('pointercancel', up);
  d.draw();
  return d;
}

function initDials() {
  const box = $('#dials');
  dials.rounds = makeDial({ title: 'ラウンド数', unit: 'ラウンド', min: LIM.roundsMin, max: LIM.roundsMax, step: 1,
    format: v => (v === 0 && G && G.mode === 'bring') ? '全部' : String(v), mood: v => moodRounds(v, G && G.mode),
    onChange: v => { if (G && G.phase === 'lobby') { G.roundsSetting = v; hostBroadcast(); } } });
  dials.time = makeDial({ title: '制限時間', unit: '秒', min: LIM.timeMin, max: LIM.timeMax, step: 5, mood: moodTime,
    onChange: v => { if (G && G.phase === 'lobby') { G.timeLimit = v; hostBroadcast(); } } });
  dials.bring = makeDial({ title: '持ち寄る数（1人）', unit: '個', min: LIM.bringMin, max: LIM.bringMax, step: 1, mood: moodBring,
    onChange: v => { if (G && G.phase === 'lobby') { G.bringCount = v; hostBroadcast(); } } });
  dials.mix = makeDial({ title: 'ジャンルのお題を混ぜる', unit: '個', min: LIM.mixMin, max: LIM.mixMax, step: 1, mood: moodMix,
    onChange: v => { if (G && G.phase === 'lobby') { G.mixCount = v; hostBroadcast(); } } });
  for (const k of ['rounds', 'time', 'bring', 'mix']) box.appendChild(dials[k].el);
}
function syncDials() {
  const bring = G.mode === 'bring';
  dials.rounds.setRange(bring ? 0 : LIM.roundsMin, LIM.roundsMax); dials.rounds.set(G.roundsSetting);
  dials.time.set(G.timeLimit);
  dials.bring.set(G.bringCount); dials.mix.set(G.mixCount);
  dials.bring.el.classList.toggle('hidden', !bring);
  dials.mix.el.classList.toggle('hidden', !bring);
}

// --- お題ノート（このブラウザに保存） ---
const NOTE_KEY = 'ishin_note_v1';
function noteLoad() {
  try { const a = JSON.parse(store.getL(NOTE_KEY) || '[]'); return Array.isArray(a) ? a.filter(x => typeof x === 'string' && x).slice(0, LIM.noteMax) : []; } catch (e) { return []; }
}
function noteSave(a) { store.setL(NOTE_KEY, JSON.stringify(a.slice(0, LIM.noteMax))); updateNoteCount(); }
function noteAdd(t) {
  t = cleanTopic(t); if (!t) return false;
  const a = noteLoad();
  if (a.includes(t)) return false;
  if (a.length >= LIM.noteMax) { toast('ノートがいっぱいです（' + LIM.noteMax + '個まで）'); return false; }
  a.unshift(t); noteSave(a); return true;
}
function updateNoteCount() { const n = noteLoad().length; $('#note-count').textContent = n ? '（' + n + '個）' : ''; }
let noteEditing = -1;
function renderNote() {
  const a = noteLoad();
  const ul = $('#note-list'); ul.innerHTML = '';
  $('#note-empty').classList.toggle('hidden', a.length > 0);
  a.forEach((t, i) => {
    const li = el('li');
    if (i === noteEditing) {
      const inp = el('input'); inp.value = t; inp.maxLength = LIM.topicLen;
      const ok = el('button', null, '保存');
      const done = () => {
        const nt = cleanTopic(inp.value);
        if (nt && (nt === t || !a.includes(nt))) { a[i] = nt; noteSave(a); }
        else if (nt) toast('同じお題がすでにあります');
        noteEditing = -1; renderNote();
      };
      ok.onclick = done; inp.onkeydown = e => { if (e.key === 'Enter' && !e.isComposing) done(); };
      li.append(inp, ok);
      setTimeout(() => inp.focus(), 0);
    } else {
      li.appendChild(el('span', 't', t));
      const ed = el('button', null, '✏️'); ed.title = '編集'; ed.onclick = () => { noteEditing = i; renderNote(); };
      const del = el('button', null, '🗑️'); del.title = '削除'; del.onclick = () => { a.splice(i, 1); noteSave(a); renderNote(); };
      li.append(ed, del);
    }
    ul.appendChild(li);
  });
}
function openNote() { $('#topbar').classList.add('hidden'); show('s-note'); noteEditing = -1; renderNote(); }

// ノートから選ぶ小窓。max=1 なら1つ選んだらすぐ決定
function openPicker(title, max, onPick) {
  const a = noteLoad();
  const sel = new Set();
  $('#picker-title').textContent = title;
  $('#picker-empty').classList.toggle('hidden', a.length > 0);
  const ul = $('#picker-list'); ul.innerHTML = '';
  const refresh = () => $$('li', ul).forEach((li, i) => { li.classList.toggle('on', sel.has(a[i])); li.classList.toggle('dis', !sel.has(a[i]) && sel.size >= max); li.firstChild.textContent = sel.has(a[i]) ? '☑' : '☐'; });
  a.forEach(t => {
    const li = el('li'); li.appendChild(el('span', null, '☐')); li.appendChild(el('span', null, t));
    li.onclick = () => {
      if (max === 1) { close(); onPick([t]); return; }
      if (sel.has(t)) sel.delete(t); else if (sel.size < max) sel.add(t);
      refresh();
    };
    ul.appendChild(li);
  });
  const close = () => $('#picker').classList.add('hidden');
  $('#picker-ok').classList.toggle('hidden', max === 1);
  $('#picker-ok').onclick = () => { close(); onPick([...sel]); };
  $('#picker-cancel').onclick = close;
  $('#picker').classList.remove('hidden');
}

// --- お題を持ち寄る ---
let collectKey = null;
function renderCollect() {
  const key = roomCode + ':' + view.bringCount;
  const box = $('#collect-inputs');
  if (key !== collectKey) {
    collectKey = key; box.innerHTML = '';
    for (let i = 0; i < view.bringCount; i++) {
      const inp = el('input'); inp.maxLength = LIM.topicLen; inp.placeholder = (i + 1) + '個目のお題（例：好きな給食は？）';
      inp.addEventListener('input', updateCollectBtn);
      inp.addEventListener('keydown', e => { if (e.key === 'Enter' && !e.isComposing) { const n = inp.nextElementSibling; if (n) n.focus(); else submitTopics(); } });
      box.appendChild(inp);
    }
  }
  const me = playerById(clientId);
  const sent = !!(me && me.submitted);
  $('#collect-desc').textContent = 'ひとり最大' + view.bringCount + '個まで。みんなのお題は全部まぜて、ランダムに出題されます。誰のお題かは公開まで秘密！' +
    (view.mixCount ? '（ジャンルのお題も' + view.mixCount + '個まざります）' : '');
  $('#collect-sent').classList.toggle('hidden', !sent);
  $('#btn-collect-send').textContent = sent ? '出し直す' : 'これで出す';
  $('#collect-total').textContent = '（集まったお題 ' + view.broughtTotal + '個）';
  const ul = $('#collect-status'); ul.innerHTML = '';
  for (const p of view.players) ul.appendChild(el('li', p.submitted ? 'done' : (!p.connected ? 'off' : ''), (p.submitted ? '✅ ' : '✏️ ') + p.name));
  $('#collect-host').classList.toggle('hidden', !isHost);
  updateCollectBtn();
}
function collectValues() { return $$('#collect-inputs input').map(i => cleanTopic(i.value)).filter(Boolean); }
function updateCollectBtn() { $('#btn-collect-send').disabled = collectValues().length === 0; }
function submitTopics() {
  const list = [...new Set(collectValues())];
  if (!list.length) { toast('お題を1つ以上書いてください'); return; }
  if ($('#collect-save').checked) { let n = 0; for (const t of list) if (noteAdd(t)) n++; if (n) toast('ノートに' + n + '個保存しました'); }
  if (isHost) hostReceiveTopics(clientId, list); else safeSend(hostConn, { t: 'topics', list });
}

// --- お題選び（ホストが出すモード） ---
function renderTopic() {
  $('#topic-round').textContent = 'ラウンド ' + view.round + ' / ' + view.totalRounds;
  $('#topic-host').classList.toggle('hidden', !isHost);
  $('#topic-wait').classList.toggle('hidden', isHost);
  if (isHost) {
    $('#topic-text').textContent = G.topic;
    renderGenreChips($('#topic-genres'));
    if (topicKey !== view.round) { topicKey = view.round; $('#in-topic').value = ''; $('#in-example').value = ''; }
  }
  renderScores($('#topic-scores'));
}
let topicKey = null;

// --- 回答 ---
let answerKey = null;
let localSubmitted = false;
let answerEndsAt = 0;
let answerMode = 'draw';

function amParticipant() { return view && (view.participants || []).includes(clientId); }

function renderAnswer() {
  const key = roomCode + ':' + view.round + ':' + view.topic;
  if (key !== answerKey) {
    answerKey = key; localSubmitted = false;
    padClear(true); $('#in-answer').value = '';
    setMode(answerMode);
  }
  answerEndsAt = Date.now() + view.remaining;
  $('#ans-round').textContent = 'ラウンド ' + view.round + ' / ' + view.totalRounds;
  $('#ans-topic').textContent = view.topic;
  const me = playerById(clientId);
  const part = amParticipant();
  const submitted = localSubmitted || (me && me.submitted);
  $('#ans-input').classList.toggle('hidden', !part || submitted);
  $('#ans-sent').classList.toggle('hidden', !part || !submitted);
  $('#ans-spectate').classList.toggle('hidden', part || (isHost && !view.hostPlays));
  if (isHost && !view.hostPlays) {
    $('#ans-spectate').classList.remove('hidden');
    $('#ans-spectate').querySelector('p').textContent = 'あなたは判定役です。みんなの回答を待っています';
  } else {
    $('#ans-spectate').querySelector('p').textContent = '途中参加なので、次のラウンドから参加できます';
  }
  const ul = $('#ans-status'); ul.innerHTML = '';
  for (const id of view.participants) {
    const p = playerById(id); if (!p) continue;
    const li = el('li', p.submitted ? 'done' : (!p.connected ? 'off' : ''), (p.submitted ? '✅ ' : '✏️ ') + p.name);
    ul.appendChild(li);
  }
  if (part && !submitted) requestAnimationFrame(padResize);
  updateSubmitBtn();
  tick();
}

function tick() {
  if (!view || view.phase !== 'answer') return;
  const rem = Math.max(0, answerEndsAt - Date.now());
  const sec = Math.ceil(rem / 1000);
  const t = $('#ans-timer'); t.textContent = sec;
  const hurry = sec <= 10;
  if (sec !== lastTickSec) { lastTickSec = sec; if (sec > 0 && sec <= 5) Sfx.tick(); }
  t.classList.toggle('hurry', hurry);
  const bar = $('#ans-bar');
  bar.style.width = (100 * rem / (view.timeLimit * 1000)) + '%';
  bar.classList.toggle('hurry', hurry);
  if (rem <= 0 && amParticipant() && !localSubmitted) {
    const me = playerById(clientId);
    if (!(me && me.submitted)) autoSubmit();
  }
}
setInterval(tick, 200);

function currentAnswer(mode) {
  if (mode === 'text') {
    const t = $('#in-answer').value.trim();
    return t ? { type: 'text', text: t.slice(0, 30) } : null;
  }
  return pad.strokes.some(s => !s.e) ? { type: 'draw', strokes: pad.strokes } : null;
}
function submitAnswer() {
  if (localSubmitted) return;
  const ans = currentAnswer(answerMode);
  if (!ans) { toast(answerMode === 'text' ? '答えを入力してください' : '答えを書いてください'); return; }
  localSubmitted = true;
  Sfx.submit();
  sendAnswer(ans);
  render();
}
function autoSubmit() {
  localSubmitted = true;
  const ans = currentAnswer(answerMode) || currentAnswer(answerMode === 'text' ? 'draw' : 'text') || { type: 'none' };
  sendAnswer(ans);
  toast('時間切れ！ 書いたところまで送信しました');
  render();
}
function updateSubmitBtn() {
  $('#btn-submit').disabled = !currentAnswer(answerMode);
}
function setMode(m) {
  answerMode = m;
  $$('.tab').forEach(t => t.classList.toggle('active', t.dataset.mode === m));
  $('#mode-draw').classList.toggle('hidden', m !== 'draw');
  $('#mode-text').classList.toggle('hidden', m !== 'text');
  if (m === 'draw') requestAnimationFrame(padResize);
  updateSubmitBtn();
}

// --- 回答カード ---
function answerCard(id, answer, opts = {}) {
  const p = playerById(id) || { name: opts.name || '?' };
  const card = el('div', 'acard');
  const who = el('div', 'who');
  who.appendChild(avatar(p, opts.idx != null ? opts.idx : playerIndex(id)));
  who.appendChild(el('span', null, p.name));
  card.appendChild(who);
  const body = el('div', 'body');
  if (!answer || answer.type === 'none') {
    body.appendChild(el('span', 'none', '（無回答）'));
  } else if (answer.type === 'text') {
    body.appendChild(el('span', 'txt', answer.text));
  } else if (answer.type === 'draw') {
    const cv = el('canvas');
    body.appendChild(cv);
    requestAnimationFrame(() => drawToCanvas(cv, answer.strokes));
    body.onclick = () => openViewer(p.name, answer.strokes);
  }
  card.appendChild(body);
  if (opts.correct != null) {
    card.classList.add(opts.correct ? 'ok' : 'ng');
    card.appendChild(el('span', 'stamp ' + (opts.correct ? 'ok' : 'ng'), opts.correct ? '⭕' : '❌'));
  }
  if (opts.points != null) card.appendChild(el('div', 'pts' + (opts.points > 0 ? ' plus' : ''), opts.points > 0 ? '+' + opts.points + '点' : '0点'));
  if (opts.judge) {
    const j = el('div', 'judge');
    const ok = el('button', 'ok' + (opts.judge.value === true ? ' on' : ''), '⭕ 成功');
    const ng = el('button', 'ng' + (opts.judge.value === false ? ' on' : ''), '❌ 失敗');
    ok.onclick = () => hostJudge(id, true);
    ng.onclick = () => hostJudge(id, false);
    j.append(ok, ng);
    card.appendChild(j);
  }
  return card;
}

function setOrigin(e) {
  const t = view.topicBy ? '📝 ' + view.topicBy + ' さんが持ち寄ったお題' : view.topicGenre ? '🎲 ジャンル：' + view.topicGenre : '';
  e.textContent = t; e.classList.toggle('hidden', !t);
}

// --- 公開・判定 ---
function renderReveal() {
  if (!view || view.phase !== 'reveal') return;
  $('#rev-round').textContent = 'ラウンド ' + view.round + ' / ' + view.totalRounds + '　回答オープン！';
  $('#rev-topic').textContent = view.topic;
  const ex = $('#rev-example');
  ex.classList.toggle('hidden', !view.example);
  ex.textContent = '例：' + (view.example || '');
  setOrigin($('#rev-origin'));
  const box = $('#rev-answers'); box.innerHTML = '';
  for (const id of view.participants) {
    box.appendChild(answerCard(id, view.answers[id], isHost ? { judge: { value: G.draftJudge[id] } } : {}));
  }
  $('#rev-host').classList.toggle('hidden', !isHost);
  $('#rev-wait').classList.toggle('hidden', isHost);
  if (isHost) $('#btn-confirm').disabled = !view.participants.every(id => typeof G.draftJudge[id] === 'boolean');
}

// --- ラウンド結果 ---
function renderResult() {
  $('#res-round').textContent = 'ラウンド ' + view.round + ' / ' + view.totalRounds + '　結果';
  $('#res-topic').textContent = view.topic;
  $('#res-bonus').classList.toggle('hidden', !view.allBonus);
  const ex = $('#res-example');
  ex.classList.toggle('hidden', !view.example);
  ex.textContent = '例：' + (view.example || '');
  setOrigin($('#res-origin'));
  const box = $('#res-answers'); box.innerHTML = '';
  for (const id of view.participants) {
    box.appendChild(answerCard(id, view.answers[id], { correct: view.judgments[id], points: view.roundPoints[id] }));
  }
  renderScores($('#res-scores'), view.roundPoints);
  $('#btn-next').classList.toggle('hidden', !isHost);
  $('#btn-next').textContent = view.round >= view.totalRounds ? '最終結果へ' : '次のラウンドへ';
  $('#res-wait').classList.toggle('hidden', isHost);
}

// --- 最終結果 ---
function renderFinal() {
  const ol = $('#fin-ranking'); ol.innerHTML = '';
  const arr = view.players.map((p, i) => ({ p, i })).sort((a, b) => b.p.score - a.p.score);
  let rank = 0, prev = null;
  arr.forEach(({ p, i }, k) => {
    if (p.score !== prev) { rank = k + 1; prev = p.score; }
    const li = el('li', rank === 1 ? 'first' : '');
    li.appendChild(el('span', 'medal', rank === 1 ? '🥇' : rank === 2 ? '🥈' : rank === 3 ? '🥉' : rank + '位'));
    li.appendChild(avatar(p, i));
    li.appendChild(el('span', 'nm', p.name));
    li.appendChild(el('span', 'sc', p.score + '点'));
    ol.appendChild(li);
  });
  // いちばん一致したラウンド
  const hist = view.history || [];
  let best = null, bestRate = -1;
  for (const h of hist) {
    const n = h.entries.length; if (!n) continue;
    const rate = h.entries.filter(e => e.correct).length / n;
    if (rate > bestRate || (rate === bestRate && best && h.entries.length > best.entries.length)) { best = h; bestRate = rate; }
  }
  $('#fin-best-card').classList.toggle('hidden', !best);
  if (best) {
    $('#fin-best-topic').textContent = 'ラウンド' + best.round + '「' + best.topic + '」' + (best.topicBy ? '（' + best.topicBy + ' さんのお題）' : '');
    const ok = best.entries.filter(e => e.correct).length;
    $('#fin-best-rate').textContent = best.entries.length + '人中 ' + ok + '人が成功' + (best.allBonus ? '（全員成功！）' : '');
    const box = $('#fin-best-answers'); box.innerHTML = '';
    for (const e of best.entries) box.appendChild(answerCard(e.id, e.answer, { correct: e.correct, name: e.name }));
  }
  $('#fin-host').classList.toggle('hidden', !isHost);
  $('#fin-wait').classList.toggle('hidden', isHost);
}

// ============================================================
//  手書きキャンバス
// ============================================================
const pad = { cv: null, ctx: null, strokes: [], undone: [], cur: null, color: PEN_COLORS[0], size: 's', eraser: false };

function padInit() {
  pad.cv = $('#pad'); pad.ctx = pad.cv.getContext('2d');
  const cv = pad.cv;
  const pos = e => {
    const r = cv.getBoundingClientRect();
    return [Math.round(clamp((e.clientX - r.left) / r.width, 0, 1) * 1000), Math.round(clamp((e.clientY - r.top) / r.height, 0, 1) * 1000)];
  };
  cv.addEventListener('pointerdown', e => {
    if (e.button > 0) return;
    e.preventDefault();
    try { cv.setPointerCapture(e.pointerId); } catch (_) {}
    const [x, y] = pos(e);
    pad.cur = { c: pad.color, w: pad.eraser ? ERASER_SIZE : PEN_SIZES[pad.size], e: pad.eraser ? 1 : 0, p: [x, y] };
    pad.undone = [];
    drawStroke(pad.ctx, pad.cur, cv.width, cv.height);
  });
  cv.addEventListener('pointermove', e => {
    if (!pad.cur) return;
    e.preventDefault();
    const evs = e.getCoalescedEvents ? e.getCoalescedEvents() : [e];
    for (const ev of (evs.length ? evs : [e])) {
      const [x, y] = pos(ev);
      const p = pad.cur.p, lx = p[p.length - 2], ly = p[p.length - 1];
      if (Math.abs(x - lx) + Math.abs(y - ly) < 3) continue;
      p.push(x, y);
      drawSegment(pad.ctx, pad.cur, lx, ly, x, y, cv.width, cv.height);
    }
  });
  const end = () => {
    if (!pad.cur) return;
    pad.strokes.push(pad.cur); pad.cur = null;
    updatePadButtons(); updateSubmitBtn();
  };
  cv.addEventListener('pointerup', end);
  cv.addEventListener('pointercancel', end);
  cv.addEventListener('lostpointercapture', end);

  const colors = $('#colors');
  PEN_COLORS.forEach((c, i) => {
    const b = el('button', 'color' + (i === 0 ? ' active' : ''));
    b.style.background = c; b.title = c;
    b.onclick = () => {
      pad.color = c; pad.eraser = false;
      $$('.color').forEach(x => x.classList.toggle('active', x === b));
      $('#tool-eraser').classList.remove('active');
    };
    colors.appendChild(b);
  });
  $$('[data-size]').forEach(b => b.onclick = () => {
    pad.size = b.dataset.size; pad.eraser = false;
    $$('[data-size]').forEach(x => x.classList.toggle('active', x === b));
    $('#tool-eraser').classList.remove('active');
  });
  $('#tool-eraser').onclick = () => {
    pad.eraser = !pad.eraser;
    $('#tool-eraser').classList.toggle('active', pad.eraser);
  };
  $('#tool-undo').onclick = () => { if (pad.strokes.length) { pad.undone.push(pad.strokes.pop()); padRedraw(); } };
  $('#tool-redo').onclick = () => { if (pad.undone.length) { pad.strokes.push(pad.undone.pop()); padRedraw(); } };
  $('#tool-clear').onclick = () => { if (pad.strokes.length) padClear(false); };
  window.addEventListener('resize', () => requestAnimationFrame(padResize));
  updatePadButtons();
}
function padResize() {
  const cv = pad.cv; if (!cv || !cv.offsetParent) return;
  const r = cv.getBoundingClientRect();
  const dpr = Math.min(window.devicePixelRatio || 1, 3);
  const w = Math.round(r.width * dpr), h = Math.round(r.height * dpr);
  if (w && (cv.width !== w || cv.height !== h)) { cv.width = w; cv.height = h; }
  padRedraw();
}
function padRedraw() {
  if (!pad.ctx) return;
  renderStrokes(pad.ctx, pad.strokes, pad.cv.width, pad.cv.height);
  updatePadButtons(); updateSubmitBtn();
}
function padClear(hard) {
  if (hard) { pad.strokes = []; pad.undone = []; }
  else { pad.undone = pad.strokes.slice().reverse(); pad.strokes = []; }
  pad.cur = null;
  padRedraw();
}
function updatePadButtons() {
  $('#tool-undo').disabled = !pad.strokes.length;
  $('#tool-redo').disabled = !pad.undone.length;
  $('#tool-clear').disabled = !pad.strokes.length;
}

function styleFor(ctx, s, W) {
  ctx.globalCompositeOperation = s.e ? 'destination-out' : 'source-over';
  ctx.strokeStyle = ctx.fillStyle = s.e ? '#000' : s.c;
  ctx.lineWidth = s.w / 1000 * W;
  ctx.lineCap = 'round'; ctx.lineJoin = 'round';
}
function drawStroke(ctx, s, W, H) {
  const p = s.p; if (!p.length) return;
  ctx.save(); styleFor(ctx, s, W);
  if (p.length === 2) {
    ctx.beginPath(); ctx.arc(p[0] / 1000 * W, p[1] / 1000 * H, ctx.lineWidth / 2, 0, Math.PI * 2); ctx.fill();
  } else {
    ctx.beginPath(); ctx.moveTo(p[0] / 1000 * W, p[1] / 1000 * H);
    for (let i = 2; i < p.length; i += 2) ctx.lineTo(p[i] / 1000 * W, p[i + 1] / 1000 * H);
    ctx.stroke();
  }
  ctx.restore();
}
function drawSegment(ctx, s, x1, y1, x2, y2, W, H) {
  ctx.save(); styleFor(ctx, s, W);
  ctx.beginPath(); ctx.moveTo(x1 / 1000 * W, y1 / 1000 * H); ctx.lineTo(x2 / 1000 * W, y2 / 1000 * H); ctx.stroke();
  ctx.restore();
}
function renderStrokes(ctx, strokes, W, H) {
  ctx.clearRect(0, 0, W, H);
  for (const s of strokes) drawStroke(ctx, s, W, H);
}
function drawToCanvas(cv, strokes) {
  const r = cv.getBoundingClientRect();
  const dpr = Math.min(window.devicePixelRatio || 1, 3);
  cv.width = Math.max(50, Math.round(r.width * dpr)); cv.height = Math.max(50, Math.round(r.height * dpr));
  renderStrokes(cv.getContext('2d'), strokes || [], cv.width, cv.height);
}
function openViewer(name, strokes) {
  $('#viewer-name').textContent = name + ' さんの回答';
  $('#viewer').classList.remove('hidden');
  requestAnimationFrame(() => drawToCanvas($('#viewer-canvas'), strokes));
}

// ============================================================
//  ホーム・共通操作
// ============================================================
function setHomeStatus(msg) { $('#home-status').textContent = msg || ''; }
function keepPeerParams() {
  let s = '';
  for (const k of ['peerhost', 'peerport', 'peerpath', 'peersecure']) if (params.get(k)) s += '&' + k + '=' + encodeURIComponent(params.get(k));
  return s;
}
function resetConnection() {
  ended = true;
  clearInterval(hbTimer); clearTimeout(revealTimer); clearTimeout(joinTimer);
  for (const c of conns.values()) { try { c.conn.close(); } catch (e) {} }
  conns.clear();
  try { hostConn && hostConn.close(); } catch (e) {}
  try { peer && peer.destroy(); } catch (e) {}
  peer = null; hostConn = null; view = null; G = null; isHost = false;
  answerKey = null; topicKey = null; collectKey = null;
}
function goHome() {
  resetConnection();
  store.del('hostRoom'); store.del('guestRoom');
  $('#topbar').classList.add('hidden');
  $('#modal').classList.add('hidden');
  show('s-home');
  setHomeStatus('');
  history.replaceState(null, '', location.pathname + (keepPeerParams() ? '?' + keepPeerParams().slice(1) : ''));
}
function leave() {
  const msg = isHost ? '部屋を閉じますか？ 参加者全員のゲームが終了します。' : '部屋から退出しますか？';
  modal(msg, [
    { label: 'やめる' },
    { label: isHost ? '部屋を閉じる' : '退出する', primary: true, onClick: () => {
      if (isHost) for (const c of conns.values()) safeSend(c.conn, { t: 'ended' });
      else safeSend(hostConn, { t: 'leave' });
      setTimeout(goHome, 200);
    } },
  ]);
}
function readName() {
  const n = $('#in-name').value.trim().slice(0, 10);
  if (!n) { setHomeStatus('なまえを入力してください'); $('#in-name').focus(); return null; }
  store.setL('name', n);
  return n;
}
function readCode() {
  const c = $('#in-code').value.trim().toUpperCase().replace(/[^A-Z0-9]/g, '');
  if (c.length !== CODE_LEN) { setHomeStatus('部屋コード（' + CODE_LEN + '文字）を入力してください'); $('#in-code').focus(); return null; }
  return c;
}

function bindSettings() {
  const label = () => {
    const st = Sfx.settings;
    const set = (id, text, on) => { const b = $(id); b.textContent = text + '：' + (on ? 'ON' : 'OFF'); b.classList.toggle('primary', on); };
    set('#set-bgm', 'BGM（音楽）', st.bgm); set('#set-se', '効果音', st.se); set('#set-grid', '手書きの方眼', st.grid);
  };
  $('#btn-settings').onclick = () => { label(); $('#settings').classList.remove('hidden'); };
  $('#set-close').onclick = () => $('#settings').classList.add('hidden');
  $('#set-bgm').onclick = () => { Sfx.setBgm(!Sfx.settings.bgm); Sfx.toggle(); label(); };
  $('#set-se').onclick = () => { Sfx.setSe(!Sfx.settings.se); Sfx.toggle(); label(); };
  $('#set-grid').onclick = () => { Sfx.setGrid(!Sfx.settings.grid); label(); };
  // ボタンを押したときの音（設定ボタンは自前の音を鳴らす）
  document.addEventListener('click', e => {
    const b = e.target.closest && e.target.closest('button');
    if (b && !b.classList.contains('set-toggle')) Sfx.click();
  });
}

function bindUI() {
  bindSettings();
  $('#in-name').value = store.getL('name') || '';
  const qRoom = (params.get('room') || '').toUpperCase();
  if (qRoom) $('#in-code').value = qRoom;

  $('#btn-create').onclick = () => { const n = readName(); if (n) { resetConnection(); hostCreate(n); } };
  $('#btn-join').onclick = () => { const n = readName(); const c = n && readCode(); if (c) { resetConnection(); guestJoin(c, n); } };
  $('#in-code').addEventListener('keydown', e => { if (e.key === 'Enter') $('#btn-join').click(); });
  $('#btn-leave').onclick = leave;
  $('#btn-copy').onclick = async () => {
    const url = location.origin + location.pathname + '?room=' + roomCode + keepPeerParams();
    try { await navigator.clipboard.writeText(url); toast('招待リンクをコピーしました'); }
    catch (e) { prompt('このリンクを送ってください', url); }
  };

  // 待機室の設定（ホスト）
  initDials();
  $('#set-hostplays').onchange = e => { if (G && G.phase === 'lobby') { G.hostPlays = e.target.checked; hostBroadcast(); } };
  $('#btn-start').onclick = () => hostStartGame();

  // お題を持ち寄る
  $('#btn-collect-send').onclick = submitTopics;
  $('#btn-collect-note').onclick = () => {
    const inputs = $$('#collect-inputs input');
    const empty = inputs.filter(i => !i.value.trim());
    if (!empty.length) { toast('空いている欄がありません'); return; }
    openPicker('ノートから選ぶ（あと' + empty.length + '個まで）', empty.length, picked => {
      picked.forEach((t, k) => { if (empty[k]) empty[k].value = t; });
      updateCollectBtn();
    });
  };
  $('#btn-collect-close').onclick = () => modal('まだ出していない人がいても、ここで締め切って始めますか？', [
    { label: 'もどる' }, { label: '始める', primary: true, onClick: hostCloseCollect },
  ]);

  // お題選び（ホスト）
  $('#btn-shuffle').onclick = () => { G.topic = randomTopic(G.topic); $('#topic-text').textContent = G.topic; $('#in-topic').value = ''; };
  $('#btn-topic-note').onclick = () => openPicker('ノートから選ぶ', 1, p => { $('#in-topic').value = p[0]; toast('「' + p[0] + '」を入れました'); });
  $('#btn-topic-save').onclick = () => {
    const t = cleanTopic($('#in-topic').value || G.topic);
    if (!t) return;
    toast(noteAdd(t) ? 'ノートに保存しました' : 'すでにノートにあります');
  };
  $('#btn-round-start').onclick = () => {
    const custom = $('#in-topic').value.trim();
    hostStartRound(custom || G.topic, $('#in-example').value.trim());
  };

  // お題ノート
  $('#btn-note-open').onclick = openNote;
  $('#btn-note-back').onclick = () => show('s-home');
  const addNote = () => { const i = $('#note-in'); if (noteAdd(i.value)) { i.value = ''; renderNote(); } else if (i.value.trim()) toast('すでにあるお題です'); };
  $('#note-add').onclick = addNote;
  $('#note-in').addEventListener('keydown', e => { if (e.key === 'Enter' && !e.isComposing) addNote(); });
  updateNoteCount();

  // 回答
  $$('.tab').forEach(t => t.onclick = () => setMode(t.dataset.mode));
  $('#in-answer').addEventListener('input', updateSubmitBtn);
  $('#in-answer').addEventListener('keydown', e => { if (e.key === 'Enter' && !e.isComposing) submitAnswer(); });
  $('#btn-submit').onclick = submitAnswer;

  // 判定・進行（ホスト）
  $('#btn-all-ok').onclick = () => { for (const id of G.participants) if (G.answers[id].type !== 'none') G.draftJudge[id] = true; renderReveal(); };
  $('#btn-confirm').onclick = () => modal('この判定で確定しますか？ 確定後は変更できません。', [
    { label: 'もどる' }, { label: '確定する', primary: true, onClick: hostConfirm },
  ]);
  $('#btn-next').onclick = hostNext;
  $('#btn-rematch').onclick = hostRematch;
  $('#btn-tolobby').onclick = hostToLobby;

  $('#viewer').onclick = () => $('#viewer').classList.add('hidden');

  window.addEventListener('beforeunload', e => {
    if (isHost && G && conns.size) { e.preventDefault(); e.returnValue = ''; }
  });
  window.addEventListener('pagehide', () => {
    if (!isHost && hostConn) safeSend(hostConn, { t: 'leave' });
  });
}

function autoResume() {
  // ページを再読み込みしたとき、同じ部屋に自動で戻る
  const qRoom = (params.get('room') || '').toUpperCase();
  const name = store.getL('name');
  if (!qRoom || !name) return;
  if (store.get('hostRoom') === qRoom) {
    // ホストが再読み込みした場合は状態が失われるため、同じコードで新しく部屋を作り直す
    setHomeStatus('');
  } else if (store.get('guestRoom') === qRoom) {
    guestJoin(qRoom, name);
  }
}

bindUI();
padInit();
show('s-home');
autoResume();

// テスト用
window.__ishin = { get view() { return view; }, get G() { return G; }, get pad() { return pad; } };
})();
