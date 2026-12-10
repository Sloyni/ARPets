import { createServer as httpServer } from 'node:http';
import { createServer as httpsServer } from 'node:https';
import { spawn } from 'node:child_process';
import { randomBytes, randomInt, timingSafeEqual } from 'node:crypto';
import { readFileSync, mkdirSync, writeFileSync, existsSync } from 'node:fs';
import { networkInterfaces } from 'node:os';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { localTls } from './tls.mjs';

const root = dirname(fileURLToPath(import.meta.url));
const state = join(process.env.LOCALAPPDATA, 'ARPetsWeb');
const address = process.argv[2];
const external = process.argv.includes('--external-renderer');
const webPort = 8766;
const setupPort = 8765;
const workerPort = 8767;
if (!Object.values(networkInterfaces()).flat().some(item => item.family === 'IPv4' && !item.internal && item.address === address)) {
  console.error('Indiquez l’adresse IPv4 locale du PC. Exemple : node WebPC/server.mjs 192.168.150.52');
  process.exit(1);
}
mkdirSync(state, { recursive: true });
const tls = localTls(join(state, 'pki'), address);
const pin = String(randomInt(10000000, 100000000));
const appUrl = `https://${address}:${webPort}/`;
const setupUrl = `http://${address}:${setupPort}/`;
const previewUrl = `http://127.0.0.1:${setupPort}/`;
const staticFiles = new Map([
  ['/', ['index.html', 'text/html; charset=utf-8']],
  ['/app.js', ['app.js', 'text/javascript; charset=utf-8']],
  ['/app.css', ['app.css', 'text/css; charset=utf-8']]
]);
let catalog = null;
let lastPoll = 0;
let id = 0;
let pending = null;
let waiting = null;
let lease = null;
const sessions = new Map();
const failures = new Map();
const actions = new Set(['', 'place', 'reset', 'fetch', 'rest', 'approach', 'back']);

function send(res, status, type, body = '', headers = {}) {
  if (res.destroyed || res.writableEnded) return;
  res.writeHead(status, {
    'Content-Type': type, 'Cache-Control': 'no-store',
    'X-Content-Type-Options': 'nosniff', 'Referrer-Policy': 'no-referrer',
    'Content-Security-Policy': "default-src 'self'; img-src 'self' blob:; media-src 'self' blob:; frame-ancestors 'none'",
    'Permissions-Policy': 'camera=(self), microphone=(self), gyroscope=(self), accelerometer=(self)',
    ...headers
  });
  res.end(body);
}
const json = (res, status, value, headers) => send(res, status, 'application/json; charset=utf-8', JSON.stringify(value), headers);

class BodyLimit extends Error {}
async function readBody(req, limit) {
  let size = 0;
  const chunks = [];
  for await (const chunk of req) {
    size += chunk.length;
    if (size > limit) throw new BodyLimit();
    chunks.push(chunk);
  }
  return Buffer.concat(chunks, size);
}

function isFrame(data) {
  if (data.length === 0) return true;
  if (data[0] !== 255 || data[1] !== 216) return false;
  let pos = 2;
  while (pos + 8 < data.length && data[pos] === 255) {
    const marker = data[pos + 1];
    const length = data.readUInt16BE(pos + 2);
    if (length < 2 || pos + 2 + length > data.length) return false;
    if ([192, 193, 194].includes(marker)) {
      return length >= 8 && data.readUInt16BE(pos + 5) === 640 && data.readUInt16BE(pos + 7) === 480;
    }
    if (marker === 218) return false;
    pos += 2 + length;
  }
  return false;
}

function dispatch() {
  if (!waiting || !pending || pending.dispatched) return;
  const worker = waiting;
  waiting = null;
  clearTimeout(worker.timer);
  pending.dispatched = true;
  send(worker.res, 200, 'application/octet-stream', pending.jpeg,
    { 'x-frame-meta': JSON.stringify(pending.meta) });
}

function finish(frame) {
  clearTimeout(frame.timer);
  if (pending === frame) pending = null;
}

async function worker(req, res) {
  const path = req.url;
  lastPoll = Date.now();
  if (path === '/catalog' && req.method === 'PUT') {
    catalog = JSON.parse((await readBody(req, 16384)).toString());
    return json(res, 200, { ok: true });
  }
  if (path === '/next' && req.method === 'GET') {
    if (waiting) return json(res, 409, { error: 'Rendu déjà connecté' });
    const entry = { res, timer: setTimeout(() => {
      if (waiting === entry) waiting = null;
      send(res, 204, 'application/octet-stream');
    }, 650) };
    waiting = entry;
    res.on('close', () => {
      clearTimeout(entry.timer);
      if (waiting === entry) waiting = null;
    });
    return dispatch();
  }
  if (req.method === 'PUT' && /^\/result\/\d+$/.test(path)) {
    const bytes = await readBody(req, 750000);
    const frame = pending;
    if (frame && frame.meta.id === Number(path.slice(8))) {
      finish(frame);
      if (bytes[0] === 255 && bytes[1] === 216) {
        const result = JSON.stringify(JSON.parse(req.headers['x-frame-meta'] || '{}'));
        send(frame.res, 200, 'image/jpeg', bytes, { 'x-frame-meta': result });
      } else json(frame.res, 502, { error: 'Image Unity invalide' });
    }
    return json(res, 200, { ok: true });
  }
  json(res, 404, { error: 'Introuvable' });
}

function session(req) {
  const key = (req.headers.cookie || '').match(/(?:^|;\s*)arpets=([a-f0-9]{48})(?:;|$)/)?.[1];
  const expires = sessions.get(key);
  return expires && expires > Date.now() ? key : '';
}

const numeric = (value, low, high, fallback = 0) =>
  typeof value === 'number' && Number.isFinite(value) ? Math.max(low, Math.min(high, value)) : fallback;

async function frontend(req, res, scheme, host) {
  if (req.headers.host !== host || (req.headers.origin && req.headers.origin !== scheme + '://' + host))
    return json(res, 403, { error: 'Adresse inattendue' });
  const path = new URL(req.url, scheme + '://' + host).pathname;
  if (req.method === 'GET' && staticFiles.has(path)) {
    const [file, mime] = staticFiles.get(path);
    return send(res, 200, mime, readFileSync(join(root, 'public', file)));
  }
  if (req.method === 'POST' && path === '/api/pair') {
    const remote = req.socket.remoteAddress;
    const attempt = failures.get(remote) || { count: 0, expires: 0 };
    if (attempt.expires < Date.now()) Object.assign(attempt, { count: 0, expires: Date.now() + 60000 });
    if (attempt.count >= 7) return json(res, 429, { error: 'Réessaie dans une minute.' });
    const input = JSON.parse((await readBody(req, 256)).toString());
    if (typeof input.pin !== 'string' || !/^\d{8}$/.test(input.pin) ||
        !timingSafeEqual(Buffer.from(input.pin), Buffer.from(pin))) {
      attempt.count++;
      failures.set(remote, attempt);
      return json(res, 401, { error: 'Code de connexion incorrect.' });
    }
    failures.delete(remote);
    const key = randomBytes(24).toString('hex');
    sessions.set(key, Date.now() + 8 * 3600000);
    for (const [token, expires] of sessions) if (expires < Date.now()) sessions.delete(token);
    return json(res, 200, { ok: true }, {
      'Set-Cookie': `arpets=${key}; Path=/; SameSite=Strict; HttpOnly${scheme === 'https' ? '; Secure' : ''}`
    });
  }

  const token = session(req);
  if (!token) return json(res, 401, { error: 'Connecte-toi au PC avec le code.' });
  if (req.method === 'GET' && path === '/api/catalog') {
    return json(res, 200, { ready: Date.now() - lastPoll < 5000 && !!catalog, breeds: catalog?.breeds || [] });
  }
  if (req.method !== 'POST' || path !== '/api/frame') return json(res, 404, { error: 'Introuvable' });

  const metaInput = JSON.parse(req.headers['x-frame-meta'] || '{}');
  if (typeof metaInput.client !== 'string' || !/^[0-9a-f-]{36}$/.test(metaInput.client))
    return json(res, 400, { error: 'Session image invalide' });
  const owner = metaInput.client;
  const now = Date.now();
  if (lease && lease.owner !== owner && lease.token !== token && now - lease.updated < 5300)
    return json(res, 409, { error: 'Le rendu est utilisé sur un autre écran.' });
  if (now - lastPoll >= 5000 || !catalog) return json(res, 503, { error: 'Unity démarre sur le PC…' });
  if (pending) return json(res, 409, { error: 'Image précédente en cours…' });
  const jpeg = await readBody(req, 700000);
  if (!isFrame(jpeg)) return json(res, 415, { error: 'Image caméra invalide.' });
  if (pending) return json(res, 409, { error: 'Image précédente en cours…' });
  if (lease && lease.owner !== owner && lease.token !== token && Date.now() - lease.updated < 5300)
    return json(res, 409, { error: 'Le rendu est utilisé sur un autre écran.' });
  lease = { owner, token, updated: Date.now() };
  const meta = {
    id: ++id, owner,
    action: actions.has(metaInput.action) ? metaInput.action : '',
    actionId: Math.trunc(numeric(metaInput.actionId, 0, 2147483647)),
    breed: Math.trunc(numeric(metaInput.breed, 0, 100)), coat: Math.trunc(numeric(metaInput.coat, 0, 20)),
    x: numeric(metaInput.x, 0, 1, .5), y: numeric(metaInput.y, 0, 1, .62),
    motion: metaInput.motion === true, yaw: numeric(metaInput.yaw, -180, 180), pitch: numeric(metaInput.pitch, 9, 72, 31)
  };
  const frame = { meta, jpeg, res, dispatched: false };
  frame.timer = setTimeout(() => {
    finish(frame);
    json(res, 504, { error: 'Le rendu Unity met trop de temps à répondre.' });
  }, 3500);
  pending = frame;
  res.on('close', () => finish(frame));
  dispatch();
}

const guard = handler => (req, res) => Promise.resolve(handler(req, res)).catch(error => {
  if (error instanceof BodyLimit) json(res, 413, { error: 'Requête trop volumineuse' });
  else if (error instanceof SyntaxError) json(res, 400, { error: 'Requête invalide' });
  else {
    console.error(error.message);
    json(res, 500, { error: 'Erreur du serveur ARPets' });
  }
});

const listener = httpServer(guard(worker));
const preview = httpServer(guard((req, res) => frontend(req, res, 'http', `127.0.0.1:${setupPort}`)));
const setup = httpServer((req, res) => {
  if (req.headers.host !== `${address}:${setupPort}`) return send(res, 403, 'text/plain', 'Adresse inattendue');
  if (req.method === 'GET' && req.url === '/ARPets-LAN.mobileconfig') {
    return send(res, 200, 'application/x-apple-aspen-config', tls.profile,
      { 'Content-Disposition': 'attachment; filename="ARPets-LAN.mobileconfig"' });
  }
  if (req.method === 'GET' && req.url === '/app.css') return send(res, 200, 'text/css; charset=utf-8', readFileSync(join(root, 'public', 'app.css')));
  if (req.method !== 'GET' || req.url !== '/') return send(res, 404, 'text/plain', 'Introuvable');
  const page = readFileSync(join(root, 'public', 'setup.html'), 'utf8').replaceAll('{{APP_URL}}', appUrl);
  send(res, 200, 'text/html; charset=utf-8', page);
});
const secure = httpsServer(tls, guard((req, res) => frontend(req, res, 'https', `${address}:${webPort}`)));
for (const server of [listener, preview, setup, secure]) {
  server.requestTimeout = 9000;
  server.headersTimeout = 8000;
  server.on('error', error => {
    console.error('[ARPets Web]', error.message);
    process.exit(1);
  });
}
await Promise.all([
  new Promise(resolve => listener.listen(workerPort, '127.0.0.1', resolve)),
  new Promise(resolve => preview.listen(setupPort, '127.0.0.1', resolve)),
  new Promise(resolve => setup.listen(setupPort, address, resolve)),
  new Promise(resolve => secure.listen(webPort, address, resolve))
]);

let unity;
if (!external) {
  const exe = join(root, '..', 'Builds', 'Web-PC', 'ARPetsWeb.exe');
  if (!existsSync(exe)) throw Error('Le lecteur Unity Builds/Web-PC/ARPetsWeb.exe est introuvable.');
  unity = spawn(exe, ['-force-d3d11', '-screen-fullscreen', '0', '-screen-width', '640', '-screen-height', '820',
    '-logFile', join(state, 'renderer.log')], { windowsHide: true, stdio: 'ignore' });
  unity.on('error', error => console.error('[Unity]', error.message));
  unity.on('exit', code => console.log('[Unity] Rendu arrêté.', code));
}
process.on('SIGINT', () => process.exit(0));
process.on('SIGTERM', () => process.exit(0));
process.on('exit', () => unity?.kill());
const launch = { setupUrl, appUrl, previewUrl, pin, pid: process.pid, unityPid: unity?.pid };
writeFileSync(join(state, 'session.json'), JSON.stringify(launch, null, 2));
console.log('Configuration iPhone :', setupUrl);
console.log('Caméra iPhone :', appUrl);
console.log('Aperçu sur ce PC :', previewUrl);
console.log('Code de connexion :', pin);
