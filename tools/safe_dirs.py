"""The guard every REDbridge script uses before it empties a folder (the owner's yes, 2026-12-21).

On 2026-12-20 tools/mask-check.py was given the game folder where its output folder goes, and its
`shutil.rmtree(out, ignore_errors=True)` deleted every file there the running game did not hold open.
So a script empties only a folder it made itself:

- a folder that does not exist is made, with a marker file (MARK) in it;
- a folder with the marker was made by this tooling before, and is emptied and made again;
- an empty folder without the marker is taken over and marked;
- a folder with something in it and no marker is refused, and nothing is deleted.

Some places are refused even with a marker: a drive's root, the user folder or one holding it, a
folder holding REDbridge's own repo, and anything inside a game install (a folder or a parent with
bin/x64/Cyberpunk2077.exe). A file that cannot be deleted stops the script instead of being skipped.
"""
import os
import shutil

MARK = ".redbridge-scratch"
REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


class RefusedFolder(RuntimeError):
    """The folder is not one this tooling may empty."""


def _plain(path):
    p = os.path.abspath(path)
    return p[4:] if p.startswith("\\\\?\\") else p


def _long(p):
    # Windows' long-path form, so folders with paths past 260 characters (#31) can be emptied.
    return "\\\\?\\" + p if os.name == "nt" and not p.startswith("\\\\") else p


def _inside(child, parent):
    c, q = os.path.normcase(child.rstrip("\\/")), os.path.normcase(parent.rstrip("\\/"))
    return c == q or c.startswith(q + os.sep)


def why_refused(path):
    """Why a folder may never be emptied, or None."""
    p = _plain(path)
    if os.path.splitdrive(p)[1].strip("\\/") == "":
        return "it is a drive's root"
    if _inside(os.path.abspath(os.path.expanduser("~")), p):
        return "it is the user folder or holds it"
    if _inside(REPO, p):
        return "it holds REDbridge's own repo"
    q = p
    while True:
        if os.path.isfile(os.path.join(q, "bin", "x64", "Cyberpunk2077.exe")):
            return f"it is in a game install ({q})"
        parent = os.path.dirname(q)
        if parent == q:
            return None
        q = parent


def fresh_dir(path):
    """An empty folder at path, made and marked by this tooling; refuses any other folder."""
    p = _plain(path)
    why = why_refused(p)
    if why:
        raise RefusedFolder(f"refusing to empty {p}: {why}")
    lp = _long(p)
    if os.path.isdir(lp):
        if os.path.isfile(os.path.join(lp, MARK)):
            shutil.rmtree(lp)  # no ignore_errors: a file that will not go stops the script
        elif any(os.scandir(lp)):
            raise RefusedFolder(f"refusing to empty {p}: not a folder REDbridge's tools made (no {MARK} in it). Give a new or empty folder.")
    elif os.path.exists(lp):
        raise RefusedFolder(f"refusing to use {p}: it is a file")
    os.makedirs(lp, exist_ok=True)
    with open(os.path.join(lp, MARK), "w", encoding="utf-8", newline="") as f:
        f.write("Made by REDbridge's tools: they may empty this folder on their next run.\n")
    return p
