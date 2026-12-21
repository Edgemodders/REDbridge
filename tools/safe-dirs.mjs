// The guard every REDbridge script uses before it empties a folder: the same rules as tools/safe_dirs.py
// (the owner's yes, 2026-12-21, after tools/mask-check.py emptied the game folder on 2026-12-20).
// A folder is emptied only when it carries MARK, which this tooling writes into each folder it makes;
// a folder with something in it and no mark is refused, and so are a drive's root, the user folder,
// a folder holding REDbridge's repo and anything inside a game install. Delete errors are not hidden.
import { existsSync, mkdirSync, readdirSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, join, parse, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

export const MARK = '.redbridge-scratch';
const REPO = resolve(dirname(fileURLToPath(import.meta.url)), '..');

const norm = (p) => resolve(p).replace(/[\\/]+$/, '').toLowerCase();
const inside = (child, parent) => norm(child) === norm(parent) || norm(child).startsWith(norm(parent) + sep);

export function whyRefused(path) {
  const p = resolve(path);
  if (p === parse(p).root) return "it is a drive's root";
  if (inside(homedir(), p)) return 'it is the user folder or holds it';
  if (inside(REPO, p)) return "it holds REDbridge's own repo";
  for (let q = p; ; q = dirname(q)) {
    if (existsSync(join(q, 'bin', 'x64', 'Cyberpunk2077.exe'))) return `it is in a game install (${q})`;
    if (dirname(q) === q) return null;
  }
}

/** An empty folder at path, made and marked by this tooling; throws for any other folder. */
export function freshDir(path) {
  const p = resolve(path);
  const why = whyRefused(p);
  if (why) throw new Error(`refusing to empty ${p}: ${why}`);
  if (existsSync(p)) {
    if (!statSync(p).isDirectory()) throw new Error(`refusing to use ${p}: it is a file`);
    if (existsSync(join(p, MARK))) rmSync(p, { recursive: true });
    else if (readdirSync(p).length > 0) throw new Error(`refusing to empty ${p}: not a folder REDbridge's tools made (no ${MARK} in it). Give a new or empty folder.`);
  }
  mkdirSync(p, { recursive: true });
  writeFileSync(join(p, MARK), "Made by REDbridge's tools: they may empty this folder on their next run.\n");
  return p;
}

/** Removes a folder this tooling made (with MARK); refuses any other. */
export function removeOwnDir(path) {
  const p = resolve(path);
  if (!existsSync(p)) return;
  const why = whyRefused(p);
  if (why) throw new Error(`refusing to remove ${p}: ${why}`);
  if (!existsSync(join(p, MARK))) throw new Error(`refusing to remove ${p}: not a folder REDbridge's tools made (no ${MARK} in it)`);
  rmSync(p, { recursive: true });
}
