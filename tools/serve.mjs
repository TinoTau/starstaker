// 本地静态服务器，用来打开 P0a 的 Web 构建。无第三方依赖。
// 用法：node tools/serve.mjs <构建目录> [端口]
// 会发送 COOP/COEP 响应头（多线程构建需要 SharedArrayBuffer），并正确处理 .gz/.br 预压缩文件。
// 注意：浏览器只在“安全上下文”（https 或 localhost）下提供 SharedArrayBuffer。
//       手机通过局域网 http://电脑IP:端口 只能打开单线程构建；多线程构建在手机上需要 https（静态托管或隧道）。
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const root = path.resolve(process.argv[2] || '.');
const port = Number(process.argv[3] || 8080);
const types = {
  '.html': 'text/html; charset=utf-8', '.js': 'application/javascript', '.mjs': 'application/javascript',
  '.wasm': 'application/wasm', '.json': 'application/json', '.css': 'text/css', '.png': 'image/png',
  '.jpg': 'image/jpeg', '.ico': 'image/x-icon', '.svg': 'image/svg+xml', '.data': 'application/octet-stream',
  '.unityweb': 'application/octet-stream', '.txt': 'text/plain; charset=utf-8',
};

// 结果回传：页面带参数 post=/p0a-result 时，测试结束后把结果 JSON 发回这里，保存到仓库的 results/ 目录。
// 手机上测试时不用再手动把文件从手机传回电脑。
const resultsDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', 'results');
function saveResult(req, res) {
  const chunks = []; let size = 0;
  req.on('data', (c) => { size += c.length; if (size > 20 * 1024 * 1024) req.destroy(); else chunks.push(c); });
  req.on('end', () => {
    try {
      const text = Buffer.concat(chunks).toString('utf8');
      const d = JSON.parse(text);
      const clean = (v) => String(v || '').replace(/[^A-Za-z0-9_.-]/g, '').slice(0, 40);
      const name = `p0a_${clean(d.build && d.build.flavor) || 'web'}_${clean(d.deviceTier) || 'device'}_${clean(d.session) || Date.now()}.json`;
      fs.mkdirSync(resultsDir, { recursive: true });
      fs.writeFileSync(path.join(resultsDir, name), text);
      console.log(`已保存结果: results/${name}  (${(d.runs || []).length} 个配置)`);
      res.writeHead(200, { 'Content-Type': 'text/plain' }); res.end('saved ' + name);
    } catch (e) { res.writeHead(400); res.end('bad result: ' + e.message); }
  });
}

http.createServer((req, res) => {
  if (req.method === 'POST' && req.url.startsWith('/p0a-result')) return saveResult(req, res);
  let rel;
  try { rel = decodeURIComponent(new URL(req.url, 'http://x').pathname); } catch { res.writeHead(400); return res.end(); }
  let file = path.join(root, rel);
  if (!file.startsWith(root)) { res.writeHead(403); return res.end(); }
  if (fs.existsSync(file) && fs.statSync(file).isDirectory()) file = path.join(file, 'index.html');
  if (!fs.existsSync(file)) { res.writeHead(404); return res.end('not found'); }

  const headers = {
    'Cross-Origin-Opener-Policy': 'same-origin',
    'Cross-Origin-Embedder-Policy': 'require-corp',
    'Cross-Origin-Resource-Policy': 'same-origin',
    'Cache-Control': 'no-cache',
  };
  let ext = path.extname(file).toLowerCase();
  if (ext === '.gz' || ext === '.br') {
    headers['Content-Encoding'] = ext === '.gz' ? 'gzip' : 'br';
    ext = path.extname(file.slice(0, -ext.length)).toLowerCase();
  }
  headers['Content-Type'] = types[ext] || 'application/octet-stream';
  headers['Content-Length'] = fs.statSync(file).size;
  res.writeHead(200, headers);
  fs.createReadStream(file).pipe(res);
}).listen(port, '0.0.0.0', () => {
  console.log(`Serving ${root}`);
  console.log(`  本机:   http://localhost:${port}/`);
  for (const list of Object.values(os.networkInterfaces()))
    for (const a of list || []) if (a.family === 'IPv4' && !a.internal) console.log(`  局域网: http://${a.address}:${port}/  （仅单线程构建可用）`);
  console.log('示例参数: ?run=B&dur=60&warm=10&post=/p0a-result   或   ?run=all&tier=PC-mid&post=/p0a-result');
  console.log(`带 post=/p0a-result 时结果自动保存到 ${resultsDir}`);
});
