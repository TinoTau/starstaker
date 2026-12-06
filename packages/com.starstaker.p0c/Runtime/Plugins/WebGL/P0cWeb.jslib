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

  // ---------- WebRTC 数据通道（不可靠传输）。信令由 C# 通过上面的 WebSocket 转发 ----------
  // 状态：0 未开始 1 正在准备 offer 2 offer 已就绪 3 通道已打开 4 失败或已关闭
  P0cRtc_Start: function () {
    var s = { pc: null, dc: null, q: [], state: 1, offer: '' };
    if (Module.p0crtc && Module.p0crtc.pc) { try { Module.p0crtc.pc.close(); } catch (e) {} }
    Module.p0crtc = s;
    try {
      if (typeof RTCPeerConnection === 'undefined') { s.state = 4; return; }
      s.pc = new RTCPeerConnection({ iceServers: [] });
      s.dc = s.pc.createDataChannel('u', { ordered: false, maxRetransmits: 0 });
      s.dc.binaryType = 'arraybuffer';
      s.dc.onopen = function () { s.state = 3; };
      s.dc.onclose = function () { s.state = 4; };
      s.dc.onmessage = function (e) {
        if (e.data instanceof ArrayBuffer) { if (s.q.length < 4096) s.q.push(new Uint8Array(e.data)); }
      };
      s.pc.onconnectionstatechange = function () {
        if (s.pc.connectionState === 'failed' || s.pc.connectionState === 'closed') s.state = 4;
      };
      var done = false;
      var finish = function () {
        if (done || s.state !== 1) return;
        done = true;
        s.offer = s.pc.localDescription ? s.pc.localDescription.sdp : '';
        s.state = s.offer ? 2 : 4;
      };
      s.pc.onicegatheringstatechange = function () { if (s.pc.iceGatheringState === 'complete') finish(); };
      s.pc.createOffer().then(function (o) { return s.pc.setLocalDescription(o); }).then(function () {
        if (s.pc.iceGatheringState === 'complete') finish(); else setTimeout(finish, 1500); // 不等太久：候选地址收集不全也发
      }).catch(function (e) { console.error('[P0c] rtc offer failed', e); s.state = 4; });
    } catch (e) { console.error('[P0c] rtc start failed', e); s.state = 4; }
  },

  P0cRtc_State: function () { return Module.p0crtc ? Module.p0crtc.state : 0; },

  // 把 offer 的 SDP 写入 ptr（UTF-8，不带结尾 0），返回字节数；放不下返回 -1
  P0cRtc_GetOffer: function (ptr, max) {
    var s = Module.p0crtc;
    if (!s || !s.offer) return 0;
    var n = lengthBytesUTF8(s.offer);
    if (n + 1 > max) return -1;
    stringToUTF8(s.offer, ptr, max);
    return n;
  },

  P0cRtc_SetAnswer: function (sdpPtr) {
    var s = Module.p0crtc;
    if (!s || !s.pc) return;
    var sdp = UTF8ToString(sdpPtr);
    s.pc.setRemoteDescription({ type: 'answer', sdp: sdp }).catch(function (e) { console.error('[P0c] rtc answer rejected', e); s.state = 4; });
  },

  P0cRtc_Send: function (ptr, len) {
    var s = Module.p0crtc;
    if (!s || s.state !== 3) return 0;
    try { s.dc.send(HEAPU8.slice(ptr, ptr + len)); } catch (e) { return 0; }
    return 1;
  },

  P0cRtc_Recv: function (ptr, max) {
    var s = Module.p0crtc;
    if (!s || s.q.length === 0) return 0;
    var m = s.q.shift();
    if (m.length > max) return -1;
    HEAPU8.set(m, ptr);
    return m.length;
  },

  P0cRtc_Close: function () {
    var s = Module.p0crtc;
    if (s && s.pc) { try { s.pc.close(); } catch (e) {} }
    if (s) s.state = 0;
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
