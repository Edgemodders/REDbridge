// Checks window.capture (issue #35) against an Electron stand-in whose page moves every frame. Its window shows on
// screen for about 8 seconds and is minimised once; nothing is written to disk.
//   node tools/capture-check.mjs <REDbridge.exe> <electron.exe>
// Any Electron works, such as REDnode's node_modules/electron/dist/electron.exe.
import { spawn, execFileSync } from 'node:child_process';
import path from 'node:path';
import fs from 'node:fs';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const scratch = fs.mkdtempSync(path.join(os.tmpdir(), 'redbridge-capture-'));
const [bridgeExe, electronExe] = process.argv.slice(2);
if (!bridgeExe || !electronExe) {
  console.error('usage: node tools/capture-check.mjs <REDbridge.exe> <electron.exe>');
  process.exit(2);
}
let failures = 0;
const ok = (cond, what, extra = '') => {
  console.log(`${cond ? 'ok  ' : 'FAIL'}  ${what}${extra ? '  ' + extra : ''}`);
  if (!cond) failures++;
};
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

function stand(role) {
  const control = path.join(scratch, `control-${role}.txt`);
  fs.writeFileSync(control, '');
  const env = { ...process.env, RB22_ROLE: role, RB22_CONTROL: control };
  delete env.ELECTRON_RUN_AS_NODE;
  const p = spawn(electronExe, [path.join(here, 'window-stand.cjs'), `--user-data-dir=${path.join(scratch, 'ud-' + role)}`], { env, stdio: ['pipe', 'pipe', 'ignore'] });
  return new Promise((resolve) => {
    p.stdout.on('data', (d) => {
      for (const line of String(d).split('\n')) {
        if (line.includes('"ready"')) resolve({ proc: p, pid: JSON.parse(line).pid, send: (m) => fs.appendFileSync(control, JSON.stringify(m) + '\n') });
      }
    });
  });
}

function bridge(args) {
  const p = spawn(bridgeExe, args, { stdio: ['pipe', 'pipe', 'pipe'] });
  let buf = Buffer.alloc(0);
  let next = 1;
  const waiting = new Map();
  const notes = [];
  const log = [];
  p.stderr.on('data', (d) => log.push(...String(d).split(/\r?\n/).filter(Boolean)));
  p.stdout.on('data', (d) => {
    buf = Buffer.concat([buf, d]);
    for (;;) {
      const end = buf.indexOf('\r\n\r\n');
      if (end < 0) return;
      const len = Number(/Content-Length: (\d+)/i.exec(buf.slice(0, end).toString())[1]);
      if (buf.length < end + 4 + len) return;
      const msg = JSON.parse(buf.slice(end + 4, end + 4 + len).toString());
      buf = buf.slice(end + 4 + len);
      if (msg.id && waiting.has(msg.id)) {
        waiting.get(msg.id)(msg);
        waiting.delete(msg.id);
      } else if (msg.method) notes.push({ ...msg, at: Date.now() });
    }
  });
  const call = (method, params) => new Promise((resolve) => {
    const id = next++;
    waiting.set(id, resolve);
    const body = Buffer.from(JSON.stringify({ jsonrpc: '2.0', id, method, params }));
    p.stdin.write(`Content-Length: ${body.length}\r\n\r\n`);
    p.stdin.write(body);
  });
  return { proc: p, call, notes, log };
}

// A JPEG's size from its first SOF marker.
function jpegSize(bytes) {
  let i = 2;
  while (i < bytes.length) {
    if (bytes[i] !== 0xff) return null;
    const marker = bytes[i + 1];
    const len = bytes.readUInt16BE(i + 2);
    if (marker >= 0xc0 && marker <= 0xc3) return { height: bytes.readUInt16BE(i + 5), width: bytes.readUInt16BE(i + 7) };
    i += 2 + len;
  }
  return null;
}

const target = await stand('target');
target.send({ animate: true });
await sleep(1200);
const cls = 'Chrome_WidgetWin_1';

const off = bridge([]);
const refused = await off.call('window.capture', { class: cls, pid: target.pid });
ok(refused.error && /--windows/.test(refused.error.message), 'window.capture refused without --windows', refused.error?.message);
off.proc.stdin.end();

const b = bridge(['--windows']);
const bad = await b.call('window.capture', { class: cls, pid: target.pid, fps: 0 });
ok(bad.error && /fps/.test(bad.error.message), 'an fps of 0 is refused', bad.error?.message);
const missing = await b.call('window.capture', { class: 'NoSuchClass_rb35' });
ok(missing.error && /No top-level window/.test(missing.error.message), 'a missing window is refused', missing.error?.message);

const started = await b.call('window.capture', { class: cls, pid: target.pid, fps: 10, maxWidth: 200 });
ok(started.result && started.result.width > 0, 'window.capture answers the window and its size', JSON.stringify(started.result ?? started.error));
const t0 = Date.now();
await sleep(3000);
const pics = b.notes.filter((n) => n.method === 'window.picture');
ok(pics.length >= 15 && pics.length <= 33, 'about 10 pictures a second for 3 s', `${pics.length} pictures`);
const first = pics[0]?.params;
const bytes = first ? Buffer.from(first.jpeg, 'base64') : Buffer.alloc(0);
const size = bytes.length ? jpegSize(bytes) : null;
ok(bytes[0] === 0xff && bytes[1] === 0xd8, 'each picture is a JPEG', bytes.length + ' bytes');
ok(size && size.width === 200 && first.width === 200 && first.height === size.height, 'no wider than maxWidth, its size as said', JSON.stringify({ size, said: first && [first.width, first.height], window: first && [first.windowWidth, first.windowHeight] }));
ok(first && first.cut === false && first.minimized === false, 'not cut, not minimised', JSON.stringify(first && { cut: first.cut, minimized: first.minimized }));
ok(pics.every((p, i) => i === 0 || p.params.seq > pics[i - 1].params.seq), 'seq rises');
const distinct = new Set(pics.map((p) => p.params.jpeg.length)).size;
ok(distinct > 3, 'the pictures change as the page moves', `${distinct} different sizes`);

// The window changes size: pictures keep coming, at the new shape.
target.send({ shrink: true });
await sleep(1500);
const after = b.notes.filter((n) => n.method === 'window.picture').slice(-1)[0]?.params;
ok(after && (after.windowWidth !== first.windowWidth || after.windowHeight !== first.windowHeight), 'after a resize the pictures follow the new size', JSON.stringify(after && [after.windowWidth, after.windowHeight]));

// Minimised: what Windows gives (reported, not required).
const found = { hwnd: started.result.hwnd }; // the captured window itself (Electron has other windows of its class)
const beforeMin = b.notes.filter((n) => n.method === 'window.picture').length;
execFileSync('powershell', ['-NoProfile', '-Command', `Add-Type -Name M -Namespace X -MemberDefinition '[DllImport("user32.dll")] public static extern bool ShowWindow(System.IntPtr h, int c);'; [X.M]::ShowWindow([IntPtr]${found.hwnd}, 6) | Out-Null`]);
await sleep(1500);
const minPics = b.notes.filter((n) => n.method === 'window.picture').slice(beforeMin);
console.log(`info  while minimised: ${minPics.length} pictures in 1.5 s${minPics.length ? `, minimized ${minPics.slice(-1)[0].params.minimized}` : ''}`);
execFileSync('powershell', ['-NoProfile', '-Command', `Add-Type -Name N -Namespace X -MemberDefinition '[DllImport("user32.dll")] public static extern bool ShowWindow(System.IntPtr h, int c);'; [X.N]::ShowWindow([IntPtr]${found.hwnd}, 4) | Out-Null`]);
await sleep(800);

const stop = await b.call('window.captureStop');
ok(stop.result === true, 'window.captureStop answers true');
await sleep(400);
const ended = b.notes.find((n) => n.method === 'window.captureEnded');
ok(ended && ended.params.reason === 'stopped', 'window.captureEnded { reason: stopped }', JSON.stringify(ended?.params));
const count = b.notes.filter((n) => n.method === 'window.picture').length;
await sleep(600);
ok(b.notes.filter((n) => n.method === 'window.picture').length === count, 'no pictures after the stop');
ok((await b.call('window.captureStop')).result === false, 'a second stop answers false');

// The window closes while captured: window.captureEnded.
await b.call('window.capture', { class: cls, pid: target.pid, fps: 5 });
await sleep(500);
const beforeClose = b.notes.length;
target.send({ quit: true });
await sleep(1500);
const closed = b.notes.slice(beforeClose).find((n) => n.method === 'window.captureEnded');
ok(closed && /closed/.test(closed.params.reason), 'window.captureEnded when the window closes', JSON.stringify(closed?.params));

b.proc.stdin.end();
await sleep(500);
console.log(b.log.filter((l) => l.includes('window.capture')).join('\n'));
console.log(`time ${((Date.now() - t0) / 1000).toFixed(1)} s`);
console.log(failures ? `\n${failures} failure(s)` : '\nAll passed');
process.exit(failures ? 1 : 0);
