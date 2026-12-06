// P0c 浏览器桥：WebSocket（二进制）、URL、下载结果文件。
mergeInto(LibraryManager.library, {
  P0cWs_Connect: function (urlPtr) {
    var url = UTF8ToString(urlPtr);
    var s = { ws: null, q: [], state: 0 }; // 0 连接中 1 已连接 3 已关闭
    if (Module.p0cws && Module.p0cws.ws) { try { Module.p0cws.ws.close(); } catch (e) {} }
    Module.p0cws = s;
    try {
      s.ws = new WebSocket(url);
      s.ws.binaryType = 'arraybuffer';
      s.ws.onopen = function () { s.state = 1; };
      s.ws.onclose = function () { s.state = 3; };
      s.ws.onerror = function () { s.state = 3; };
      s.ws.onmessage = function (e) {
        if (e.data instanceof ArrayBuffer) { if (s.q.length < 4096) s.q.push(new Uint8Array(e.data)); }
      };
    } catch (e) { s.state = 3; }
  },

  P0cWs_State: function () { return Module.p0cws ? Module.p0cws.state : 3; },

  P0cWs_Send: function (ptr, len) {
    var s = Module.p0cws;
    if (!s || s.state !== 1) return 0;
    try { s.ws.send(HEAPU8.slice(ptr, ptr + len)); } catch (e) { return 0; }
    return 1;
  },

  // 取一条消息写入 ptr；没有消息返回 0；消息比缓冲区大返回 -1 并丢弃
  P0cWs_Recv: function (ptr, max) {
    var s = Module.p0cws;
    if (!s || s.q.length === 0) return 0;
    var m = s.q.shift();
    if (m.length > max) return -1;
    HEAPU8.set(m, ptr);
    return m.length;
  },

  P0cWs_Close: function () {
    var s = Module.p0cws;
    if (s && s.ws) { try { s.ws.close(); } catch (e) {} }
  },

  // kind: 0=URL 查询串 1=host（含端口） 2=协议（http: / https:）
  P0cWeb_GetString: function (kind) {
    var s = '';
    try {
      if (kind === 0) s = window.location.search || '';
      else if (kind === 1) s = window.location.host || '';
      else if (kind === 2) s = window.location.protocol || '';
    } catch (e) {}
    var n = lengthBytesUTF8(s) + 1;
    var p = _malloc(n);
    stringToUTF8(s, p, n);
    return p;
  },

  P0cWeb_Download: function (namePtr, textPtr) {
    try {
      var blob = new Blob([UTF8ToString(textPtr)], { type: 'application/json' });
      var a = document.createElement('a');
      a.href = URL.createObjectURL(blob);
      a.download = UTF8ToString(namePtr);
      document.body.appendChild(a);
      a.click();
      setTimeout(function () { document.body.removeChild(a); URL.revokeObjectURL(a.href); }, 1000);
    } catch (e) { console.error('[P0c] download failed', e); }
  },

  P0cWeb_IsMobile: function () {
    try { return /Android|iPhone|iPad|iPod|Mobile/i.test(navigator.userAgent) || (navigator.maxTouchPoints > 1 && /Macintosh/.test(navigator.userAgent)) ? 1 : 0; } catch (e) { return 0; }
  }
});
