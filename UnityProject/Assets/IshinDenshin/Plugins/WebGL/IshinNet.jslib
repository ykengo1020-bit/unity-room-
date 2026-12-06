// 以心伝心ゲーム：ブラウザ側の通信（PeerJS / WebRTC）と日本語入力ダイアログ。
// C# からは NetBridge.cs 経由で呼ばれる。ブラウザ → C# への通知はキューに入れて C# が毎フレーム取りに来る。
var IshinNetLib = {
  $IN: {
    peer: null, role: null, conns: {}, seq: 0, q: [], ready: 0, hb: null,
    inputResult: null, inputEl: null, ended: false,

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

    closeDialog: function (result) {
      if (IN.inputEl && IN.inputEl.parentNode) IN.inputEl.parentNode.removeChild(IN.inputEl);
      IN.inputEl = null;
      IN.inputResult = JSON.stringify(result);
    }
  },

  // PeerJS を読み込む（ビルドに埋め込んだもの → だめなら CDN）
  IshinNet_Init: function () {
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
    root.style.cssText = 'position:fixed;inset:0;z-index:2147483647;background:rgba(58,46,42,.55);display:flex;align-items:center;justify-content:center;padding:16px;font-family:"M PLUS Rounded 1c","Hiragino Maru Gothic ProN","Yu Gothic",system-ui,sans-serif;';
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
    inp.style.cssText = 'width:100%;box-sizing:border-box;font-size:20px;padding:12px 14px;border:2px solid #f0e2d4;border-radius:12px;outline:none;color:#3a2e2a;';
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
