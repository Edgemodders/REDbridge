// Checks the window.* methods (issue #22) against two Electron stand-ins: an owner window whose
// page is titled like a webview, and a framed target standing in for the game. They show on screen
// for about 8 seconds; the check presses Ctrl+Alt+Shift+F11 once (the release key it registers).
//   node tools/window-check.mjs <REDbridge.exe> <electron.exe>
// Any Electron works, such as REDnode's node_modules/electron/dist/electron.exe.
import { spawn, execFileSync } from 'node:child_process';
import path from 'node:path';
import fs from 'node:fs';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const scratch = fs.mkdtempSync(path.join(os.tmpdir(), 'redbridge-window-'));
const [bridgeExe, electronExe] = process.argv.slice(2);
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

// JSON-RPC over stdio, Content-Length framed.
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
      } else if (msg.method) notes.push(msg);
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

const owner = await stand('owner');
const target = await stand('target');
await sleep(800);
const cls = 'Chrome_WidgetWin_1';

// Off without --windows.
const off = bridge([]);
const refused = await off.call('window.find', { class: cls });
ok(refused.error && /--windows/.test(refused.error.message), 'window.find refused without --windows', refused.error?.message);
off.proc.stdin.end();

const b = bridge(['--windows']);
let found = (await b.call('window.find', { class: cls, pid: target.pid })).result;
ok(found && found.pid === target.pid && found.title === 'rb22-target', 'window.find by class and pid', JSON.stringify(found?.rect));
const framedClient = found && { w: found.clientWidth, h: found.clientHeight };
ok(found && (BigInt(found.style) & 0xC00000n) !== 0n, 'the target starts framed', found?.style);
ok((await b.call('window.find', { class: 'NoSuchClass_rb22' })).result === null, 'window.find of a missing class answers null');

const predock = found.rect; // #37: where undocking puts it back
// #37: the target sent to the bottom before docking; docking puts it in front of its owner.
const ownerWin = (await b.call('window.find', { class: 'Chrome_WidgetWin_1', pid: owner.pid })).result;
const zOrder = (hwnds) => execFileSync('powershell', ['-NoProfile', '-Command', `Add-Type -Name Z -Namespace X -MemberDefinition '[DllImport("user32.dll")] public static extern System.IntPtr GetWindow(System.IntPtr h, uint c); [DllImport("user32.dll")] public static extern System.IntPtr GetTopWindow(System.IntPtr h); [DllImport("user32.dll")] public static extern bool SetWindowPos(System.IntPtr h, System.IntPtr a, int x, int y, int cx, int cy, uint f);'; ${hwnds.lower ? `[X.Z]::SetWindowPos([IntPtr]${hwnds.lower}, [IntPtr]1, 0, 0, 0, 0, 0x13) | Out-Null;` : ''} $h = [X.Z]::GetTopWindow([IntPtr]::Zero); $i = 0; $o = @{}; while ($h -ne [IntPtr]::Zero) { $o[[string]$h.ToInt64()] = $i; $i++; $h = [X.Z]::GetWindow($h, 2) }; "$($o['${hwnds.a}']) $($o['${hwnds.b}'])"`]).toString().trim().split(' ').map(Number);
if (ownerWin) {
  const [t0, o0] = zOrder({ lower: found.hwnd, a: found.hwnd, b: ownerWin.hwnd });
  ok(o0 < t0, 'before docking, the target is behind its owner', `z target ${t0}, owner ${o0}`);
}

const bad = await b.call('window.dock', { class: cls, pid: target.pid, owner: { pid: owner.pid, title: 'rb22-owner' }, webview: 'rb22-webview', releaseKey: 'Ctrl+Hyper+Q' });
ok(bad.error && /not a key/.test(bad.error.message), 'a bad release key is refused', bad.error?.message);

const docked = await b.call('window.dock', { class: cls, pid: target.pid, owner: { pid: owner.pid, title: 'rb22-owner' }, webview: 'rb22-webview', releaseKey: 'Ctrl+Alt+Shift+F11' });
let s = docked.result;
ok(s && s.docked, 'window.dock answers docked', docked.error?.message ?? '');
ok(s && s.releaseKeyRegistered, 'the release key is registered');
await sleep(400);
s = (await b.call('window.state')).result;
found = (await b.call('window.find', { class: cls, pid: target.pid })).result;
ok(s.webviewRect && s.webviewRect.width > 800, 'the webview is found by UI Automation', JSON.stringify(s.webviewRect));
ok(found && (BigInt(found.style) & 0xC00000n) === 0n && (BigInt(found.style) & 0x80000000n) !== 0n, 'the frame is off (a popup)', found?.style);
ok(found && found.rect.width === framedClient.w && found.rect.height === framedClient.h, 'the window keeps its client size', `${found?.rect.width}x${found?.rect.height} vs ${framedClient?.w}x${framedClient?.h}`);
ok(found && found.owner !== 0, 'the window is owned', String(found?.owner));
ok(s.before && s.before.x === predock.x && s.before.y === predock.y && s.before.width === predock.width, 'the answer keeps the place before docking (#37)', `${JSON.stringify(s.before)} vs ${JSON.stringify(predock)}`);
if (ownerWin && found) {
  const [t1, o1] = zOrder({ a: found.hwnd, b: ownerWin.hwnd });
  ok(t1 < o1, 'docking puts the target in front of its owner (#37)', `z target ${t1}, owner ${o1}`);
}
if (!s.webviewRect || !found) {
  // Every check below places the window against the webview. On the dev PC, UI Automation now and
  // then sees no Chromium document at all (VS Code's own included), so say so instead of falling
  // over on the missing place.
  console.log('\nNOT RUN: every later check (centred, follows the owner, hidden and shown, the inset, the release key, hung and answering, lost) needs the webview\'s place, and UI Automation found no webview. On the dev PC this comes and goes with the machine; check that VS Code\'s own webviews are seen before reading it as REDbridge\'s fault.');
  target.send({ quit: true });
  owner.send({ quit: true });
  b.proc.stdin.end();
  await sleep(500);
  console.log(`\n${failures} failure(s), the rest not run`);
  process.exit(1);
}
const wv = s.webviewRect;
const cx = wv.x + Math.floor((wv.width - found.rect.width) / 2);
const cy = wv.y + Math.floor((wv.height - found.rect.height) / 2);
ok(Math.abs(found.rect.x - cx) <= 1 && Math.abs(found.rect.y - cy) <= 1, 'centred in the bigger webview', `${found.rect.x},${found.rect.y} vs ${cx},${cy}`);
ok(s.shown, 'shown');

// The owner moves: the window follows.
owner.send({ move: [260, 200] });
await sleep(500);
s = (await b.call('window.state')).result;
found = (await b.call('window.find', { class: cls, pid: target.pid })).result;
const cx2 = s.webviewRect.x + Math.floor((s.webviewRect.width - found.rect.width) / 2);
ok(s.webviewRect.x !== wv.x && Math.abs(found.rect.x - cx2) <= 1, 'follows the webview when the owner moves', `webview ${s.webviewRect.x},${s.webviewRect.y}, window ${found.rect.x},${found.rect.y}`);

// The game moves itself: put back.
execFileSync('powershell', ['-NoProfile', '-Command', `Add-Type -Name W -Namespace X -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetWindowPos(System.IntPtr h, System.IntPtr a, int x, int y, int cx, int cy, uint f);'; [X.W]::SetWindowPos([IntPtr]${found.hwnd}, [IntPtr]::Zero, 5, 5, 0, 0, 0x15) | Out-Null`]);
await sleep(300);
const back = (await b.call('window.find', { class: cls, pid: target.pid })).result;
ok(back.rect.x === found.rect.x && back.rect.y === found.rect.y, 'a window moved away is put back', `${back.rect.x},${back.rect.y}`);

// The page changes title (another tab shown): hidden, then shown again.
const before = b.notes.length;
owner.send({ page: 'another tab' });
await sleep(900);
s = (await b.call('window.state')).result;
ok(!s.shown, 'hidden while the webview is not found');
ok(b.notes.slice(before).some((n) => n.method === 'window.shown' && n.params.shown === false), 'window.shown false sent');
owner.send({ page: 'rb22-webview' });
await sleep(1200);
s = (await b.call('window.state')).result;
ok(s.shown, 'shown again when the webview comes back');

// The release key.
const beforeKey = b.notes.length;
execFileSync('powershell', ['-NoProfile', '-Command', "Add-Type -AssemblyName System.Windows.Forms; [System.Windows.Forms.SendKeys]::SendWait('^%+{F11}')"]);
await sleep(600);
const released = b.notes.slice(beforeKey).find((n) => n.method === 'window.released');
ok(!!released, 'window.released on the release key', JSON.stringify(released?.params ?? null));

// #26: window.reclip, and a size change of the window clears its region and sets it again.
ok((await b.call('window.reclip', { holdMs: 150 })).result === true, 'window.reclip answers true while docked');
await sleep(600);
s = (await b.call('window.state')).result;
ok(s.shown, 'shown again after window.reclip\'s hold');
target.send({ shrink: true });
await sleep(900);
ok(b.log.some((l) => /window: the window's size changed .* its region is cleared and set again/.test(l)), 'a size change clears the region and sets it again', b.log.filter((l) => /size changed/.test(l)).join(' | '));
s = (await b.call('window.state')).result;
ok(s.shown, 'and the window shows after it');
target.send({ unshrink: true }); // back, for the undock's check of the client size
await sleep(900);

// Undock: owner and region cleared, the frame put back around the same client area.
const at = (await b.call('window.find', { class: cls, pid: target.pid })).result;
const und = (await b.call('window.undock')).result;
ok(und && !und.docked && und.ended === 'undocked', 'window.undock', JSON.stringify(und?.ended));
ok((await b.call('window.reclip')).result === false, 'window.reclip answers false with nothing docked');
await sleep(200);
const after = (await b.call('window.find', { class: cls, pid: target.pid })).result;
ok(after.owner === 0, 'owner cleared');
// The client size it had docked (the #26 step above resized it, and Electron's scaled units may bring it back a pixel off).
ok((BigInt(after.style) & 0xC00000n) !== 0n && after.clientWidth === at.clientWidth && after.clientHeight === at.clientHeight, 'the frame is back, with the same client size', `${after.style} ${after.clientWidth}x${after.clientHeight} vs ${at.clientWidth}x${at.clientHeight}`);
// #37: back where it was before docking (its size too when its client size is the same as then).
ok(after.rect.x === predock.x && after.rect.y === predock.y, 'undocking puts the window back where it was before docking (#37)', `${JSON.stringify(after.rect)} vs ${JSON.stringify(predock)}`);
ok(/^place/.test(und?.restored ?? ''), 'the answer says what was put back', JSON.stringify(und?.restored));
if (/^place and size/.test(und?.restored ?? '')) {
  ok(after.rect.width === predock.width && after.rect.height === predock.height, 'and its size', `${after.rect.width}x${after.rect.height} vs ${predock.width}x${predock.height}`);
}

// Dock again with an inset at the bottom: centred in the webview less the inset.
const inset = { bottom: 120 };
const badInset = await b.call('window.dock', { class: cls, pid: target.pid, owner: { pid: owner.pid, title: 'rb22-owner' }, webview: 'rb22-webview', inset: { left: -1 } });
ok(badInset.error && /inset/.test(badInset.error.message), 'a negative inset is refused', badInset.error?.message);
const badPlace = await b.call('window.dock', { class: cls, pid: target.pid, owner: { pid: owner.pid, title: 'rb22-owner' }, webview: 'rb22-webview', place: { x: 0, y: 0, width: 0, height: 10 } });
ok(badPlace.error && /place/.test(badPlace.error.message), 'a place with no width is refused (#37)', badPlace.error?.message);
const given = { x: 140, y: 160, width: predock.width, height: predock.height };
await b.call('window.dock', { class: cls, pid: target.pid, owner: { pid: owner.pid, title: 'rb22-owner' }, webview: 'rb22-webview', inset, place: given });
await sleep(400);
s = (await b.call('window.state')).result;
ok(s.before && s.before.x === 140 && s.before.y === 160, 'a given place is the one kept (#37)', JSON.stringify(s.before));
found = (await b.call('window.find', { class: cls, pid: target.pid })).result;
const iy = s.webviewRect.y + Math.floor((s.webviewRect.height - 120 - found.rect.height) / 2);
ok(s.inset?.bottom === 120 && Math.abs(found.rect.y - iy) <= 1, 'centred above the inset', `y ${found.rect.y} vs ${iy}, inset ${JSON.stringify(s.inset)}`);

// The target stops answering: its owner is cleared until it answers again.
const beforeHang = b.notes.length;
target.send({ hang: 9000 });
await sleep(7000);
s = (await b.call('window.state')).result;
found = (await b.call('window.find', { class: cls, pid: target.pid })).result;
ok(s.hung && found.owner === 0, 'a window that does not answer is hung, its owner cleared', `hung ${s.hung}, owner ${found.owner}`);
ok(b.notes.slice(beforeHang).some((n) => n.method === 'window.hung'), 'window.hung sent');
// The release key while it does not answer (REDcode's ask on #22): the docking thread hears it,
// not the window's. This docking uses the default key, Ctrl+Alt+Backspace.
const beforeHungKey = b.notes.length;
execFileSync('powershell', ['-NoProfile', '-Command', "Add-Type -AssemblyName System.Windows.Forms; [System.Windows.Forms.SendKeys]::SendWait('^%{BACKSPACE}')"]);
await sleep(600);
ok(b.notes.slice(beforeHungKey).some((n) => n.method === 'window.released'), 'the release key works while the window does not answer');
await sleep(2300);
s = (await b.call('window.state')).result;
found = (await b.call('window.find', { class: cls, pid: target.pid })).result;
ok(!s.hung && found.owner !== 0, 'answering again: owned again', `hung ${s.hung}, owner ${found.owner}`);
ok(b.notes.slice(beforeHang).some((n) => n.method === 'window.answering'), 'window.answering sent');

// The target closes: window.lost.
await sleep(300);
const beforeLost = b.notes.length;
target.send({ quit: true });
await sleep(1000);
const lost = b.notes.slice(beforeLost).find((n) => n.method === 'window.lost');
ok(lost && lost.params.reason === 'window', 'window.lost when the window closes', JSON.stringify(lost?.params ?? null));
s = (await b.call('window.state')).result;
ok(!s.docked && s.ended === 'window', 'state says the docking ended', JSON.stringify(s.ended));

owner.send({ quit: true });
b.proc.stdin.end();
await sleep(500);
console.log(b.log.filter((l) => l.includes('window')).join('\n'));
console.log(failures ? `\n${failures} failure(s)` : '\nAll passed');
process.exit(failures ? 1 : 0);
