// 以心伝心ゲーム：ブラウザ側の通信（PeerJS / WebRTC）と日本語入力ダイアログ。
// C# からは NetBridge.cs 経由で呼ばれる。ブラウザ → C# への通知はキューに入れて C# が毎フレーム取りに来る。
var IshinNetLib = {
  $IN: {
    peer: null, role: null, conns: {}, seq: 0, q: [], ready: 0, hb: null,
    hub: null, hq: [], inputResult: null, inputEl: null, ended: false, editEl: null, editFont: 0.4, editChanged: false, editDone: false,

    push: function (o) { IN.q.push(JSON.stringify(o)); },

    str: function (s) {
      var n = lengthBytesUTF8(s) + 1;
      var b = _malloc(n);
      stringToUTF8(s, b, n);
      return b;
    },

    opts: function (json) {
      var o = {};
      try { o = JSON.parse(json) || {}; } catch (e) { o = {}; }
      o.debug = 0;
      return o;
    },

    attach: function (conn, pid) {
      IN.conns[pid] = { conn: conn, last: Date.now() };
      var closed = false;
      var onClose = function () {
        if (closed) return;
        closed = true;
        var c = IN.conns[pid];
        if (c && c.conn === conn) { delete IN.conns[pid]; IN.push({ ev: 'close', pid: pid }); }
      };
      conn._ishinClose = onClose;
      conn.on('open', function () {
        var c = IN.conns[pid]; if (c) c.last = Date.now();
        IN.push({ ev: 'conn', pid: pid });
      });
      conn.on('data', function (d) {
        var c = IN.conns[pid];
        if (!c || c.conn !== conn) return;
        c.last = Date.now();
        // 生存確認はブラウザ側だけで処理する（Unity が止まっていても切断扱いにならないように）
        if (d && d.t === 'ping') { try { conn.send({ t: 'pong' }); } catch (e) {} return; }
        if (d && d.t === 'pong') return;
        IN.push({ ev: 'data', pid: pid, data: d });
      });
      conn.on('close', onClose);
      conn.on('error', onClose);
    },

    startHeartbeat: function () {
      clearInterval(IN.hb);
      IN.hb = setInterval(function () {
        var now = Date.now();
        for (var pid in IN.conns) {
          var c = IN.conns[pid];
          if (now - c.last > 15000) {
            try { c.conn.close(); } catch (e) {}
            if (c.conn._ishinClose) c.conn._ishinClose();
            continue;
          }
          if (IN.role === 'host' && c.conn.open) { try { c.conn.send({ t: 'ping' }); } catch (e) {} }
        }
      }, 3000);
    },

    newPeer: function (id, json) {
      var o = IN.opts(json);
      var p = id ? new window.Peer(id, o) : new window.Peer(o);
      p.on('error', function (err) { IN.push({ ev: 'error', type: (err && err.type) || 'unknown' }); });
      p.on('disconnected', function () {
        if (!IN.ended && IN.peer === p) { try { p.reconnect(); } catch (e) {} }
      });
      return p;
    },

    reset: function () {
      IN.ended = true;
      clearInterval(IN.hb);
      for (var pid in IN.conns) { try { IN.conns[pid].conn.close(); } catch (e) {} }
      IN.conns = {};
      if (IN.peer) { try { IN.peer.destroy(); } catch (e) {} }
      IN.peer = null;
      IN.q = [];
    },


    // ---------- 公開部屋の受付（サーバーなし）----------
    // 決まった名前（HUB_ID）の PeerJS 接続を、誰かのブラウザが「受付係」として引き受ける。
    // 受付係が閉じたら、残っている人の中から自動で次の受付係が決まる。
    HUB_ID: 'ishin-denshin-hub-v1',

    hubPush: function (o) { IN.hq.push(JSON.stringify(o)); },

    hubStatus: function (s) {
      var H = IN.hub; if (!H) return;
      H.status = s;
      IN.hubPush({ t: 'status', s: s, hub: H.isHub });
    },

    hubRoomList: function () {
      var H = IN.hub, now = Date.now(), out = [];
      for (var k in H.rooms) {
        var r = H.rooms[k];
        if (now - r.at < 20000) out.push({ code: r.code, host: r.host, n: r.n, max: r.max, mode: r.mode, phase: r.phase });
      }
      return out;
    },

    hubOnline: function () { return Object.keys(IN.hub.clients).length + 1; },

    hubPushRooms: function () {
      var H = IN.hub; if (!H) return;
      var d = { t: 'rooms', list: IN.hubRoomList(), online: IN.hubOnline() };
      IN.hubPush(d);
      for (var k in H.clients) { var c = H.clients[k]; if (c.open) { try { c.send(d); } catch (e) {} } }
    },

    hubHandle: function (pid, d) {
      var H = IN.hub; if (!H || !d || !d.t) return;
      var now = Date.now();
      if (d.t === 'hello' || d.t === 'list') {
        var rep = { t: 'rooms', list: IN.hubRoomList(), online: IN.hubOnline() };
        if (pid === 'self') IN.hubPush(rep);
        else { var c = H.clients[pid]; if (c && c.open) { try { c.send(rep); } catch (e) {} } }
      } else if (d.t === 'reg' && d.room && d.room.code) {
        var r = d.room;
        var code = String(r.code).slice(0, 8);
        H.rooms[code] = { code: code, host: String(r.host || '').slice(0, 12), n: r.n | 0, max: (r.max | 0) || 8,
          mode: String(r.mode || '').slice(0, 20), phase: String(r.phase || '').slice(0, 12), from: pid, at: now };
        IN.hubPushRooms();
      } else if (d.t === 'unreg') {
        var r2 = H.rooms[d.code];
        if (r2 && r2.from === pid) { delete H.rooms[d.code]; IN.hubPushRooms(); }
      }
    },

    // 自分の部屋の登録・解除や一覧の要求を、受付係（自分自身かもしれない）へ送る
    hubSendRaw: function (d) {
      var H = IN.hub; if (!H) return;
      if (H.isHub) IN.hubHandle('self', d);
      else if (H.conn && H.conn.open) { try { H.conn.send(d); } catch (e) {} }
    },

    hubRetry: function (ms) {
      var H = IN.hub; if (!H) return;
      clearTimeout(H.retryT);
      H.retryT = setTimeout(function () {
        if (IN.hub === H && !H.stopped && !H.conn && !H.isHub) { IN.hubCleanup(H); IN.hubConnect(); }
      }, ms);
    },

    hubCleanup: function (H) {
      try { if (H.conn) H.conn.close(); } catch (e) {}
      try { if (H.peer) H.peer.destroy(); } catch (e) {}
      try { if (H.hubPeer) H.hubPeer.destroy(); } catch (e) {}
      H.conn = null; H.peer = null; H.hubPeer = null; H.isHub = false; H.starting = false; H.clients = {}; H.rooms = {};
    },

    hubConnect: function () {
      var H = IN.hub; if (!H || H.stopped) return;
      H.starting = true; IN.hubStatus('connecting');
      var p;
      try { p = new window.Peer(IN.opts(H.json)); } catch (e) { H.starting = false; IN.hubStatus('off'); return; }
      H.peer = p;
      p.on('open', function () { if (IN.hub === H && H.peer === p) IN.hubTryHub(); });
      p.on('error', function (e) {
        if (IN.hub !== H || H.peer !== p) return;
        if (e && e.type === 'peer-unavailable') IN.hubBecome();
        else if (!H.isHub) { H.starting = false; IN.hubStatus('off'); IN.hubRetry(8000); }
      });
      p.on('disconnected', function () { try { p.reconnect(); } catch (e) {} });
    },

    hubTryHub: function () {
      var H = IN.hub, p = H.peer, done = false;
      var c = p.connect(IN.HUB_ID, { serialization: 'json', reliable: true });
      var to = setTimeout(function () { if (!done) { done = true; try { c.close(); } catch (e) {} IN.hubBecome(); } }, 5000);
      c.on('open', function () {
        if (done) return; done = true; clearTimeout(to);
        H.conn = c; H.starting = false; IN.hubStatus('online');
        try { c.send({ t: 'hello' }); } catch (e) {}
        if (H.myRoom) { try { c.send({ t: 'reg', room: H.myRoom }); } catch (e) {} }
      });
      c.on('data', function (d) { if (d && d.t === 'rooms') IN.hubPush(d); });
      c.on('close', function () {
        if (H.conn === c) { H.conn = null; IN.hubStatus('connecting'); IN.hubRetry(300 + Math.random() * 1500); }
      });
      c.on('error', function () { if (!done) { done = true; clearTimeout(to); IN.hubBecome(); } });
    },

    // 受付係になる（だれもいなかったとき）
    hubBecome: function () {
      var H = IN.hub; if (!H || H.isHub || H.hubPeer || H.stopped) return;
      var hp;
      try { hp = new window.Peer(IN.HUB_ID, IN.opts(H.json)); } catch (e) { return; }
      H.hubPeer = hp;
      hp.on('open', function () {
        if (IN.hub !== H) return;
        H.isHub = true; H.starting = false; IN.hubStatus('online');
        if (H.myRoom) IN.hubHandle('self', { t: 'reg', room: H.myRoom });
        IN.hubPushRooms();
      });
      hp.on('error', function (e) {
        if (e && e.type === 'unavailable-id') {   // ほかの人が先に受付係になった
          try { hp.destroy(); } catch (er) {}
          if (H.hubPeer === hp) H.hubPeer = null;
          IN.hubRetry(400 + Math.random() * 800);
        }
      });
      hp.on('connection', function (c) {
        H.clients[c.peer] = c;
        c.on('open', function () { H.clients[c.peer] = c; });
        c.on('data', function (d) { IN.hubHandle(c.peer, d); });
        c.on('close', function () {
          delete H.clients[c.peer];
          for (var k in H.rooms) if (H.rooms[k].from === c.peer) delete H.rooms[k];
          IN.hubPushRooms();
        });
      });
      hp.on('disconnected', function () { try { hp.reconnect(); } catch (e) {} });
    },

    closeDialog: function (result) {
      if (IN.inputEl && IN.inputEl.parentNode) IN.inputEl.parentNode.removeChild(IN.inputEl);
      IN.inputEl = null;
      IN.inputResult = JSON.stringify(result);
    }
  },

  // PeerJS を読み込む（ビルドに埋め込んだもの → だめなら CDN）
  IshinNet_Init: function () {
    // 入力欄もゲームと同じ丸ゴシック（M PLUS Rounded 1c）で表示する。PC に入っていないので Web フォントを読み込む
    if (!document.getElementById('ishin-font')) {
      try {
        var lk = document.createElement('link');
        lk.id = 'ishin-font'; lk.rel = 'stylesheet';
        lk.href = 'https://fonts.googleapis.com/css2?family=M+PLUS+Rounded+1c:wght@700;800&display=swap';
        document.head.appendChild(lk);
      } catch (e) {}
    }
    if (IN.ready === 1 || IN.loading) return;
    if (window.Peer) { IN.ready = 1; return; }
    try {
      if (typeof window.__ishinPeerSrc === 'string') (0, eval)(window.__ishinPeerSrc);
    } catch (e) { console.warn('PeerJS (embedded) failed', e); }
    if (window.Peer) { IN.ready = 1; return; }
    IN.loading = true;
    var s = document.createElement('script');
    s.src = 'https://cdn.jsdelivr.net/npm/peerjs@1.5.5/dist/peerjs.min.js';
    s.onload = function () { IN.ready = window.Peer ? 1 : -1; IN.loading = false; };
    s.onerror = function () { IN.ready = -1; IN.loading = false; };
    document.head.appendChild(s);
  },

  IshinNet_Ready: function () { return IN.ready; },

  IshinNet_Host: function (prefixPtr, codePtr, optsPtr) {
    IN.reset();
    IN.ended = false;
    IN.role = 'host';
    var prefix = UTF8ToString(prefixPtr), code = UTF8ToString(codePtr), json = UTF8ToString(optsPtr);
    try {
      var p = IN.newPeer(prefix + code, json);
      IN.peer = p;
      p.on('open', function (id) { if (IN.peer === p) IN.push({ ev: 'open', id: id }); });
      p.on('connection', function (conn) {
        if (IN.peer !== p) return;
        IN.seq++;
        IN.attach(conn, 'k' + IN.seq);
      });
      IN.startHeartbeat();
    } catch (e) {
      console.warn(e);
      IN.push({ ev: 'error', type: 'init-failed' });
    }
  },

  IshinNet_Join: function (prefixPtr, codePtr, optsPtr) {
    IN.reset();
    IN.ended = false;
    IN.role = 'guest';
    var prefix = UTF8ToString(prefixPtr), code = UTF8ToString(codePtr), json = UTF8ToString(optsPtr);
    try {
      var p = IN.newPeer(null, json);
      IN.peer = p;
      p.on('open', function () {
        if (IN.peer !== p) return;
        var conn = p.connect(prefix + code, { reliable: true });
        IN.attach(conn, 'host');
      });
      IN.startHeartbeat();
    } catch (e) {
      console.warn(e);
      IN.push({ ev: 'error', type: 'init-failed' });
    }
  },

  IshinNet_Send: function (pidPtr, jsonPtr) {
    var c = IN.conns[UTF8ToString(pidPtr)];
    if (!c || !c.conn.open) return;
    try { c.conn.send(JSON.parse(UTF8ToString(jsonPtr))); } catch (e) { console.warn('send failed', e); }
  },

  IshinNet_CloseConn: function (pidPtr) {
    var pid = UTF8ToString(pidPtr);
    var c = IN.conns[pid];
    if (!c) return;
    delete IN.conns[pid];
    setTimeout(function () { try { c.conn.close(); } catch (e) {} }, 300);
  },


  // 公開部屋の受付を始める／やめる
  IshinNet_HubStart: function (optsPtr) {
    if (IN.hub && !IN.hub.stopped) return;
    var H = IN.hub = { json: UTF8ToString(optsPtr), stopped: false, peer: null, hubPeer: null, conn: null, isHub: false,
      starting: false, clients: {}, rooms: {}, status: 'off', retryT: null, tick: null, myRoom: null, beat: 0 };
    H.tick = setInterval(function () {
      if (IN.hub !== H) return;
      if (H.isHub) {
        var now = Date.now(), ch = false;
        for (var k in H.rooms) if (now - H.rooms[k].at > 20000) { delete H.rooms[k]; ch = true; }
        if (ch) IN.hubPushRooms();
      }
      // 自分の部屋は定期的に登録し直す（受付係が替わっても消えないように）
      if (H.myRoom && ++H.beat % 8 === 0) IN.hubSendRaw({ t: 'reg', room: H.myRoom });
    }, 1000);
    IN.hubConnect();
  },

  IshinNet_HubStop: function () {
    var H = IN.hub; if (!H) return;
    H.stopped = true;
    clearInterval(H.tick); clearTimeout(H.retryT);
    if (H.myRoom) IN.hubSendRaw({ t: 'unreg', code: H.myRoom.code });
    var h2 = H;
    setTimeout(function () { IN.hubCleanup(h2); }, 300);   // 解除の知らせを送ってから閉じる
    IN.hub = null;
    IN.hq = [];
  },

  // {"t":"reg","room":{...}} / {"t":"unreg","code":"..."} / {"t":"list"}
  IshinNet_HubSend: function (jsonPtr) {
    var H = IN.hub; if (!H) return;
    var d; try { d = JSON.parse(UTF8ToString(jsonPtr)); } catch (e) { return; }
    if (!d || !d.t) return;
    if (d.t === 'reg' && d.room) H.myRoom = d.room;
    else if (d.t === 'unreg') H.myRoom = null;
    IN.hubSendRaw(d);
  },

  IshinNet_HubPoll: function () {
    if (!IN.hq.length) return 0;
    return IN.str(IN.hq.shift());
  },

  IshinNet_Shutdown: function () { IN.reset(); },

  IshinNet_Poll: function () {
    if (!IN.q.length) return 0;
    return IN.str(IN.q.shift());
  },

  // 日本語を入力するための HTML ダイアログ（Unity の入力欄は日本語入力に弱いため）
  IshinNet_ShowInput: function (titlePtr, valuePtr, maxLen, placeholderPtr) {
    var title = UTF8ToString(titlePtr), value = UTF8ToString(valuePtr), ph = UTF8ToString(placeholderPtr);
    IN.inputResult = null;
    if (IN.inputEl && IN.inputEl.parentNode) IN.inputEl.parentNode.removeChild(IN.inputEl);
    var fs = document.fullscreenElement || document.webkitFullscreenElement;
    if (fs && fs.tagName === 'CANVAS') {
      try { (document.exitFullscreen || document.webkitExitFullscreen).call(document); } catch (e) {}
      fs = null;
    }
    var root = document.createElement('div');
    root.style.cssText = 'position:fixed;inset:0;z-index:2147483647;background:rgba(58,46,42,.55);display:flex;align-items:center;justify-content:center;padding:16px;font-family:"M PLUS Rounded 1c","Hiragino Maru Gothic ProN",Meiryo,"Yu Gothic UI",sans-serif;font-weight:700;';
    var box = document.createElement('div');
    box.style.cssText = 'background:#fff;border-radius:18px;padding:18px;width:min(420px,100%);box-shadow:0 10px 30px rgba(0,0,0,.25);color:#3a2e2a;';
    var h = document.createElement('div');
    h.textContent = title;
    h.style.cssText = 'font-weight:800;font-size:17px;margin-bottom:10px;';
    var inp = document.createElement('input');
    inp.type = 'text';
    inp.value = value;
    inp.placeholder = ph;
    if (maxLen > 0) inp.maxLength = maxLen;
    inp.setAttribute('autocomplete', 'off');
    inp.style.cssText = 'width:100%;box-sizing:border-box;font:inherit;font-size:20px;padding:12px 14px;border:2px solid #f0e2d4;border-radius:12px;outline:none;color:#3a2e2a;';
    var row = document.createElement('div');
    row.style.cssText = 'display:flex;gap:10px;margin-top:14px;';
    var mk = function (label, bg, fg) {
      var b = document.createElement('button');
      b.type = 'button';
      b.textContent = label;
      b.style.cssText = 'flex:1;font:inherit;font-weight:800;font-size:16px;padding:12px;border-radius:12px;border:2px solid #3a2e2a;background:' + bg + ';color:' + fg + ';cursor:pointer;';
      return b;
    };
    var cancel = mk('キャンセル', '#fff', '#3a2e2a');
    var ok = mk('決定', '#ff6f61', '#fff');
    cancel.onclick = function () { IN.closeDialog({ ok: false }); };
    ok.onclick = function () { IN.closeDialog({ ok: true, value: inp.value }); };
    inp.addEventListener('keydown', function (e) {
      e.stopPropagation();
      if (e.key === 'Enter' && !e.isComposing && e.keyCode !== 229) { e.preventDefault(); ok.onclick(); }
      else if (e.key === 'Escape') { cancel.onclick(); }
    });
    ['keyup', 'keypress'].forEach(function (t) { inp.addEventListener(t, function (e) { e.stopPropagation(); }); });
    root.addEventListener('mousedown', function (e) { if (e.target === root) cancel.onclick(); });
    row.appendChild(cancel); row.appendChild(ok);
    box.appendChild(h); box.appendChild(inp); box.appendChild(row);
    root.appendChild(box);
    (fs || document.body).appendChild(root);
    IN.inputEl = root;
    setTimeout(function () { try { inp.focus(); inp.select(); } catch (e) {} }, 30);
  },

  IshinNet_PollInput: function () {
    if (IN.inputResult === null) return 0;
    var r = IN.inputResult;
    IN.inputResult = null;
    return IN.str(r);
  },

  // ===== その場で入力（ポップアップなし）：Unity の入力欄の上に HTML の入力欄を重ねる =====
  IshinNet_EditBegin: function (valuePtr, maxLen, phPtr, fontFrac, centered) {
    var value = UTF8ToString(valuePtr), ph = UTF8ToString(phPtr);
    if (IN.editEl && IN.editEl.parentNode) IN.editEl.parentNode.removeChild(IN.editEl);
    var fs = document.fullscreenElement || document.webkitFullscreenElement;
    if (fs && fs.tagName === 'CANVAS') {
      try { (document.exitFullscreen || document.webkitExitFullscreen).call(document); } catch (e) {}
    }
    var inp = document.createElement('input');
    inp.type = 'text'; inp.value = value; inp.placeholder = ph;
    if (maxLen > 0) inp.maxLength = maxLen;
    inp.setAttribute('autocomplete', 'off');
    inp.setAttribute('enterkeyhint', 'done');
    inp.style.cssText = 'position:fixed;z-index:2147483646;box-sizing:border-box;margin:0;padding:0 14px;border:2px solid #ff6f61;border-radius:12px;outline:none;background:#fffdfa;color:#3a2e2a;font-family:"M PLUS Rounded 1c","Hiragino Maru Gothic ProN",Meiryo,"Yu Gothic UI",sans-serif;font-weight:700;text-align:' + (centered ? 'center' : 'left') + ';';
    IN.editEl = inp; IN.editFont = fontFrac; IN.editChanged = false; IN.editDone = false;
    inp.addEventListener('input', function () { IN.editChanged = true; });
    inp.addEventListener('keydown', function (e) {
      e.stopPropagation();
      if (e.key === 'Enter' && !e.isComposing) { IN.editDone = true; inp.blur(); }
    });
    inp.addEventListener('keyup', function (e) { e.stopPropagation(); });
    inp.addEventListener('blur', function () { IN.editDone = true; IN.editChanged = true; });
    document.body.appendChild(inp);
    inp.style.left = '-9999px'; inp.style.top = '0px'; inp.style.width = '10px'; inp.style.height = '10px';
    setTimeout(function () { try { inp.focus(); var n = inp.value.length; inp.setSelectionRange(n, n); } catch (e) {} }, 0);
  },

  // 左・上・幅・高さは Unity 画面に対する割合（0〜1）
  IshinNet_EditRect: function (x, y, w, h, visible) {
    var inp = IN.editEl;
    if (!inp) return;
    var c = Module['canvas'];
    if (!c) return;
    var r = c.getBoundingClientRect();
    inp.style.display = visible ? 'block' : 'none';
    inp.style.left = (r.left + x * r.width) + 'px';
    inp.style.top = (r.top + y * r.height) + 'px';
    inp.style.width = (w * r.width) + 'px';
    inp.style.height = (h * r.height) + 'px';
    inp.style.fontSize = Math.max(12, IN.editFont * h * r.height) + 'px';
  },

  IshinNet_EditPoll: function () {
    var inp = IN.editEl;
    if (!inp || !IN.editChanged) return 0;
    IN.editChanged = false;
    var done = IN.editDone;
    var res = JSON.stringify({ v: inp.value, d: done ? 1 : 0 });
    if (done) { if (inp.parentNode) inp.parentNode.removeChild(inp); IN.editEl = null; IN.editDone = false; }
    return IN.str(res);
  },

  IshinNet_EditEnd: function () {
    var inp = IN.editEl;
    if (inp && inp.parentNode) inp.parentNode.removeChild(inp);
    IN.editEl = null; IN.editDone = false; IN.editChanged = false;
  },

  IshinNet_CopyText: function (textPtr) {
    var t = UTF8ToString(textPtr);
    var fallback = function () {
      try {
        var ta = document.createElement('textarea');
        ta.value = t; ta.style.position = 'fixed'; ta.style.opacity = '0';
        document.body.appendChild(ta); ta.select(); document.execCommand('copy');
        document.body.removeChild(ta);
      } catch (e) {}
    };
    try {
      if (navigator.clipboard && navigator.clipboard.writeText) navigator.clipboard.writeText(t).catch(fallback);
      else fallback();
    } catch (e) { fallback(); }
  },

  IshinNet_GetParam: function (namePtr) {
    var v = '';
    try { v = new URLSearchParams(location.search).get(UTF8ToString(namePtr)) || ''; } catch (e) {}
    return IN.str(v);
  }
};

autoAddDeps(IshinNetLib, '$IN');
mergeInto(LibraryManager.library, IshinNetLib);
