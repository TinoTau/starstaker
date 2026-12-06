// P0a 浏览器桥：读取 URL 参数、内存、下载体积，保存/下载结果文件。
mergeInto(LibraryManager.library, {
  // kind: 0=URL 查询串 1=userAgent
  P0aWeb_GetString: function (kind) {
    var s = '';
    try {
      if (kind === 0) s = window.location.search || '';
      else if (kind === 1) s = navigator.userAgent || '';
    } catch (e) {}
    var n = lengthBytesUTF8(s) + 1;
    var p = _malloc(n);
    stringToUTF8(s, p, n);
    return p;
  },

  P0aWeb_LsGet: function (keyPtr) {
    var s = '';
    try { s = window.localStorage.getItem(UTF8ToString(keyPtr)) || ''; } catch (e) {}
    var n = lengthBytesUTF8(s) + 1;
    var p = _malloc(n);
    stringToUTF8(s, p, n);
    return p;
  },

  P0aWeb_LsSet: function (keyPtr, valPtr) {
    try {
      var k = UTF8ToString(keyPtr), v = UTF8ToString(valPtr);
      if (v.length === 0) window.localStorage.removeItem(k); else window.localStorage.setItem(k, v);
    } catch (e) {}
  },

  P0aWeb_Download: function (namePtr, textPtr, mimePtr) {
    try {
      var blob = new Blob([UTF8ToString(textPtr)], { type: UTF8ToString(mimePtr) });
      var a = document.createElement('a');
      a.href = URL.createObjectURL(blob);
      a.download = UTF8ToString(namePtr);
      document.body.appendChild(a);
      a.click();
      setTimeout(function () { document.body.removeChild(a); URL.revokeObjectURL(a.href); }, 1000);
    } catch (e) { console.error('[P0a] download failed', e); }
  },

  // kind: 0=WASM 堆字节 1=JS 堆已用字节(仅 Chromium) 2=累计网络传输字节 3=performance.now()
  //       4=crossOriginIsolated 5=hardwareConcurrency 6=devicePixelRatio 7=deviceMemory(GB) 8=是否移动端 UA
  P0aWeb_Number: function (kind) {
    try {
      switch (kind) {
        case 0:
          if (typeof wasmMemory !== 'undefined' && wasmMemory.buffer) return wasmMemory.buffer.byteLength;
          if (typeof HEAPU8 !== 'undefined') return HEAPU8.length;
          return -1;
        case 1: return (performance && performance.memory) ? performance.memory.usedJSHeapSize : -1;
        case 2:
          var total = 0, list = performance.getEntriesByType('resource');
          for (var i = 0; i < list.length; i++) total += (list[i].transferSize || 0);
          var nav = performance.getEntriesByType('navigation');
          for (var j = 0; j < nav.length; j++) total += (nav[j].transferSize || 0);
          return total;
        case 3: return performance.now();
        case 4: return (typeof self !== 'undefined' && self.crossOriginIsolated) ? 1 : 0;
        case 5: return navigator.hardwareConcurrency || -1;
        case 6: return window.devicePixelRatio || 1;
        case 7: return navigator.deviceMemory || -1;
        case 8: return /Android|iPhone|iPad|iPod|Mobile/i.test(navigator.userAgent) ? 1 : 0;
      }
    } catch (e) {}
    return -1;
  }
});
