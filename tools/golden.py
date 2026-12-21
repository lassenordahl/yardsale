#!/usr/bin/env python3
"""Regenerate parity goldens from the frozen web reference.

Each reference/scripts/golden-<name>.mjs writes its files into reference/goldens/. `tools/dev golden <name>` runs one,
`all` runs every one, `--list` names them. Goldens are committed; regenerate only when the reference changes.
"""
import argparse
import subprocess
import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SCRIPTS = ROOT / "reference/scripts"


def names():
    return sorted(path.stem.removeprefix("golden-") for path in SCRIPTS.glob("golden-*.mjs"))


def ensure_modules():
    if not (ROOT / "reference/web/node_modules/three").is_dir():
        print("Installing the reference's pinned node modules (three, jolt-physics).", flush=True)
        subprocess.run(["npm", "install", "--silent"], cwd=ROOT / "reference/web", check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("name", nargs="?")
    parser.add_argument("--list", action="store_true")
    args = parser.parse_args()
    if args.list or not args.name:
        print("Goldens: " + (", ".join(names()) or "(none yet)"))
        return 0
    chosen = names() if args.name == "all" else [args.name]
    unknown = [name for name in chosen if name not in names()]
    if unknown:
        print(f"Unknown golden {', '.join(unknown)}. Known: {', '.join(names())}", file=sys.stderr)
        return 2
    ensure_modules()
    (ROOT / "reference/goldens").mkdir(exist_ok=True)
    for name in chosen:
        started = time.monotonic()
        code = subprocess.run(["node", str(SCRIPTS / f"golden-{name}.mjs")], cwd=ROOT / "reference").returncode
        print(f"golden {name}: {'ok' if code == 0 else f'failed (exit {code})'} in {time.monotonic() - started:.1f} s", flush=True)
        if code:
            return code
    return 0


if __name__ == "__main__":
    sys.exit(main())
